# Part 2 — Daily & Weekly Checklists, Prioritization & Milestones

---

## 4. Daily End-of-Day Checklist

> Run this before you close your laptop. Every day. It takes 10 minutes.

### The Checklist

```
┌─────────────────────────────────────────────────────────┐
│                   END OF DAY — 10 MIN                   │
├─────────────────────────────────────────────────────────┤
│                                                         │
│  📝 LEARN                                               │
│  □ What is the ONE thing I understood today that I      │
│    didn't understand yesterday?                         │
│  □ Did I add any new entries to my notes?               │
│                                                         │
│  🚧 BLOCKERS                                            │
│  □ Am I stuck on anything right now?                    │
│  □ Did I ask for help or am I silently struggling?      │
│  □ Any access/setup issue still unresolved?             │
│                                                         │
│  ❓ QUESTIONS                                            │
│  □ What should I ask someone tomorrow?                  │
│  □ Who specifically should I ask?                       │
│  □ Write the question down NOW.                         │
│                                                         │
│  🗂️ NOTES                                               │
│  □ Spend 5 min cleaning today's notes.                  │
│  □ Any acronyms I heard but didn't add to my list?      │
│  □ Any "I'll remember this" moments? Write them down.   │
│                                                         │
│  🌅 TOMORROW                                             │
│  □ What is my #1 goal for tomorrow morning?             │
│  □ Anything I should re-read with fresh eyes?           │
│  □ Any meetings I should prepare for?                   │
│                                                         │
│  🧠 HONESTY CHECK                                       │
│  □ Is there something I'm pretending to understand?     │
│  □ If yes — add it to "Questions to Ask" for tomorrow.  │
│                                                         │
└─────────────────────────────────────────────────────────┘
```

### Why This Works

- **"What did I learn?"** forces you to consolidate. If you can't name one thing, you need to re-plan tomorrow.
- **"Am I silently struggling?"** catches the most common senior engineer mistake — spending 3 hours on something a teammate could solve in 5 minutes.
- **"Something I'm pretending to understand?"** is the most important question. Every new joiner nods along to things they don't get. This forces honesty.

---

## 5. Weekly Review Checklist

> Do this every Friday afternoon or Monday morning. 20 minutes.

### 🔧 Technical Understanding

- [ ] Can I explain what our main service does to a non-technical person?
- [ ] Do I understand the request flow for at least one feature end-to-end?
- [ ] Can I run the primary service locally without looking at my notes?
- [ ] Did I read any code this week? What did I learn from it?
- [ ] Do I understand one more component/service than last week?

### 🏢 Domain Understanding

- [ ] Can I explain the business problem our team solves?
- [ ] Do I understand the key user workflows?
- [ ] Have I learned any new domain terminology this week?
- [ ] Can I connect a technical decision to a business reason?

### 🕳️ Gap Analysis

| Area | Confident (7+/10)? | If No → Action |
|------|-------------------|----------------|
| What the main service does | | Ask lead for walkthrough |
| How to run it locally | | Pair with someone on setup |
| How deployment works | | Watch someone deploy or read CI config |
| Who owns what | | Update team map, ask in stand-up |
| Current sprint priorities | | Attend planning, read the board |
| How to debug a basic issue | | Ask for the team's debugging playbook |
| The domain / business logic | | Schedule 30 min with PM or domain expert |

### 👥 People

- [ ] Did I have at least one meaningful 1:1 conversation this week?
- [ ] Is there someone I should connect with next week?
- [ ] Did I thank anyone who helped me this week?

### 🤥 Honesty Corner

Write down up to 3 things you are **still pretending to understand**:

1. _______________
2. _______________
3. _______________

For each → decide: **Ask someone Monday** or **Read code/docs to figure it out myself**.

---

## 6. How to Decide What Is Important vs. Noise

### The Signal vs. Noise Framework

```
                    RELEVANT TO MY WORK NOW
                    ┌──────────────┬──────────────┐
 URGENT /          │   🔴 DO NOW   │  🟡 BOOKMARK  │
 TIME-SENSITIVE    │   Learn it   │  Save for    │
                    │   immediately│  later       │
                    ├──────────────┼──────────────┤
 NOT URGENT        │  🟢 SCHEDULE  │  ⚪ IGNORE    │
                    │  Learn this  │  Don't even  │
                    │  week/month  │  save it     │
                    └──────────────┴──────────────┘
                    YES                NO
```

### Applying the Framework

#### Meetings

| Meeting Type | First 2 Weeks | After Week 2 |
|-------------|---------------|--------------|
| Daily standup | 🔴 Always | 🔴 Always |
| Sprint planning | 🔴 Notes | 🔴 Volunteer |
| 1:1 with manager | 🔴 Never skip | 🔴 Never skip |
| Architecture review | 🟢 Listen | 🟡 Participate |
| Cross-team syncs | 🟡 Listen | 🟢 Skip unless relevant |
| All-hands | 🟢 Domain context | ⚪ Optional |

**Rule**: < 8 people → attend. 30+ people → optional for the first month.

#### Slack Messages

| Channel Type | Action |
|-------------|--------|
| Your team's channel | 🔴 Read everything |
| Incident/outage channel | 🟡 Skim. Note what breaks and why. |
| General engineering | 🟢 Skim once a day |
| Random/social | ⚪ Ignore until settled |
| Systems you don't work on | ⚪ Mute |

**Rule**: If Slack takes > 20 min/day in your first month, you're in too many channels.

#### Documentation

| Doc Type | Action |
|---------|--------|
| READMEs of your team's repos | 🔴 Read immediately |
| ADRs (Architecture Decision Records) | 🟡 Skim titles, read relevant ones |
| Wiki pages about your domain | 🟢 Read high-level, bookmark rest |
| Company engineering standards | 🟢 Skim for critical conventions |
| Docs about systems you don't own | ⚪ Ignore until needed |
| Historical RFCs | ⚪ Ignore. Context comes from code and people. |

**Rule**: If a doc is 6+ months old and unupdated, verify with a human.

#### Codebases & Repositories

| Repo Type | Action |
|----------|--------|
| Your team's main 2–3 repos | 🔴 Clone, read, run locally |
| Shared libraries you depend on | 🟡 Skim the API surface only |
| Other team's services you call | 🟢 Read the API contract only |
| Infra repos (Terraform, Helm) | ⚪ Ignore unless DevOps-heavy |
| Anything with "legacy"/"deprecated" | ⚪ Ignore |

**Rule**: Deeply read **at most 3 repos** in your first month.

#### Tickets / Board

| Ticket Type | Action |
|------------|--------|
| Your assigned tickets | 🔴 Obviously |
| Recently completed (last 2 sprints) | 🟡 Read for team context |
| Backlog | 🟢 Skim titles for roadmap |
| Other team's boards | ⚪ Ignore |
| Stale backlog (3+ months old) | ⚪ Ignore |

### The 3-Bucket Rule

Every piece of new info goes into one bucket:

| Bucket | Action | Example |
|--------|--------|---------|
| 🔴 **Learn Now** | Spend time today | "How does our auth middleware work?" (blocking ticket) |
| 🟡 **Save Later** | Bookmark, revisit within 2 weeks | "How does event replay work?" (interesting, not urgent) |
| ⚪ **Ignore Now** | Don't even bookmark | "Marketing analytics pipeline?" (not your domain) |

> **The biggest mistake is treating everything as 🔴.** Most things are 🟡 or ⚪.

---

## 7. What a Strong 5 YOE Engineer Should Have By…

### End of Week 1

| Area | Expected State |
|------|---------------|
| Access & Tools | All accounts active, IDE set up, repos cloned |
| Local Dev | Main service runs locally, can hit `/health` |
| Mental Map | Know top 3 services and their purpose (one sentence each) |
| People | Met manager, buddy, and 3+ teammates |
| Notes | Started at least 5 note categories |
| Code | Read at least 3 recent PRs |
| First Contribution | Submitted or started 1 small PR |

### End of Week 2

| Area | Expected State |
|------|---------------|
| Architecture | Can draw the system diagram from memory (roughly) |
| Code Flow | Traced 2–3 end-to-end request paths |
| Domain | Understand the core business problem |
| Local Dev | Can run service AND dependencies, make code change and see it |
| Deployment | Understand how code gets to production (high level) |
| Shipped | 1–2 small PRs merged |
| Team | Understand sprint rituals and team workflow |

### End of Month 1

| Area | Expected State |
|------|---------------|
| Tickets | Completed 3–5 tickets (bug fixes or small features) |
| Code Ownership | Comfortable modifying code in 1–2 services |
| Debugging | Can debug basic issues independently |
| Code Review | Actively reviewing teammates' PRs, left meaningful comments |
| Domain | Understand 80% of conversations in team meetings |
| Deployment | Deployed your own code at least once |
| On-call | Understand on-call process (not yet on rotation) |
| Relationships | Have a go-to person for each area (DB, infra, domain, arch) |

### End of Month 3

| Area | Expected State |
|------|---------------|
| Ownership | Own a feature area or component |
| Medium Tickets | Independently taking and completing medium-sized work |
| Design | Participating in design discussions with opinions |
| Code Review | Catching real issues, not just style nits |
| Domain | Deep understanding of your team's domain |
| On-call | On the on-call rotation, can handle P3/P4 independently |
| Improvement | Identified and proposed 1+ improvements |
| Trust | Manager assigns medium features without micro-management |
| Cross-team | Understand how your team fits in the bigger picture |

### 90-Day Progression

```
WEEK:  1       2       3       4       5-6     7-8     9-12
       │       │       │       │       │       │       │
SETUP  ████████░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░░
LEARN  ████████████████████████████████░░░░░░░░░░░░░░░░░
SHIP   ░░░░░░░░█████████████████████████████████████████
OWN    ░░░░░░░░░░░░░░░░░░░░░░░░███████████████████████
TRUST  ░░░░░░░░░░░░████████████████████████████████████

       │ SURVIVE │ NAVIGATE │ CONTRIBUTE │──── OWN ────│
```

### Anti-Patterns by Milestone

| Milestone | 🔴 Red Flag (behind) | 🟢 On Track |
|-----------|---------------------|-------------|
| Week 1 | Can't run service locally, no notes | Service running, 5+ note categories |
| Week 2 | Haven't read code, no PR | Traced 2 flows, 1 PR merged |
| Month 1 | Still asking basic setup Qs, 0 tickets | 3+ tickets, reviewing PRs |
| Month 3 | Need hand-holding for every task | Taking medium tickets independently |
