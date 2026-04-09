# Part 3 — Common Mistakes & Reusable Templates

---

## 8. Common Mistakes New Joiners Make

> These are patterns I've seen repeatedly across multiple companies. Every single one feels natural in the moment but slows you down.

### Mistake 1: Trying to Understand Everything at Once

**What it looks like**: Reading every repo, attending every meeting, skimming every wiki page, asking about every service.

**Why it happens**: You're used to being competent. Not understanding feels uncomfortable. So you try to brute-force understanding of the entire system.

**Why it's wrong**: You end up with shallow knowledge of everything and deep knowledge of nothing. You can't contribute because you don't understand anything well enough to make changes.

**What to do instead**: Focus on **2–3 services maximum** for the first month. Understand them top-to-bottom. Ignore everything else until needed.

> **Mantra**: *"Depth in 3 services beats breadth across 15."*

---

### Mistake 2: Not Taking Notes

**What it looks like**: "I'll remember this." You don't.

**Why it happens**: Taking notes in front of people feels junior. Also, you're in back-to-back meetings and context-switching all day.

**Why it's wrong**: By Week 3, you've heard 200+ new terms, names, services, and processes. Your brain cannot hold all of this without a system.

**What to do instead**: Use the 12-category note framework from Part 1. Keep your note-taking app open at all times. Write down anything you've had to look up twice.

> **Mantra**: *"If I didn't write it down, I didn't learn it."*

---

### Mistake 3: Not Asking Questions (or Asking Too Late)

**What it looks like**: Spending 3 hours debugging something that a teammate could explain in 5 minutes.

**Why it happens**: You don't want to look incompetent. You're worried you "should" know this already.

**Why it's wrong**: Everyone expects new joiners to ask questions. What they don't expect is radio silence followed by missed deadlines.

**The 30-minute rule**: If you've been stuck for 30 minutes with no progress, ask someone. Frame it as: *"I've tried X and Y, but I'm still stuck on Z. Can you point me in the right direction?"*

> **Mantra**: *"Asking early is strong. Asking after wasting 4 hours is embarrassing."*

---

### Mistake 4: Pretending to Understand

**What it looks like**: Nodding along when someone explains the "settlement reconciliation batch job" and you have no idea what any of those words mean together.

**Why it happens**: Social pressure. You're the new senior engineer. You feel like you should get it.

**Why it's wrong**: You'll nod along in a design review, then build the wrong thing because you didn't actually understand the requirement.

**What to do instead**: Say: *"Can you explain what X means in our context? I want to make sure I have the right mental model."* Nobody thinks less of you for this. They think less of you when you build the wrong thing.

> **Mantra**: *"Clarity now is cheaper than rework later."*

---

### Mistake 5: Focusing on Tools Instead of Domain

**What it looks like**: Spending Day 2 deep-diving into the CI/CD pipeline, or customizing your IDE to match the team's exact setup, or learning the internal deployment tool.

**Why it happens**: Tools feel safe. They're technical. You can "win" at learning a tool. Domain knowledge is fuzzy and harder to measure.

**Why it's wrong**: Nobody cares if you've mastered Jenkins. They care if you understand why orders get stuck in "PENDING" state.

**What to do instead**: Prioritize domain knowledge in Week 1–2. Tools can be learned on-demand when you need them.

> **Mantra**: *"Understand the business before you optimize the toolchain."*

---

### Mistake 6: Suggesting Changes Too Early

**What it looks like**: "At my last company, we used X and it was way better." (Said on Day 4.)

**Why it happens**: Pattern recognition. You see something that looks suboptimal and your senior instincts kick in.

**Why it's wrong**: Every codebase has ugly parts that exist for reasons you don't know yet. You will seem arrogant, not helpful.

**What to do instead**: Write down your observations in a private note. Revisit after 4–6 weeks. If it still seems wrong, you now have context to suggest it constructively.

> **Mantra**: *"Earn the context before you earn the right to criticize."*

---

### Mistake 7: Comparing to Previous Company Out Loud

**What it looks like**: "At [Previous Company], we did it this way…" (Repeatedly.)

**Why it happens**: Your previous company is your only frame of reference. It's natural.

**Why it's wrong**: It signals that you haven't committed to this team yet. Also, every company's context is different — what worked there may not work here.

**What to do instead**: Internalize comparisons. Use them to understand differences, not to judge. If you have a genuinely useful pattern from your past role, share it as a suggestion, not a comparison: *"I've seen Y approach work well for this kind of problem — would that fit here?"*

---

### Mistake 8: Not Shipping Anything in Week 1–2

**What it looks like**: You spend 2 weeks "still ramping up" without any commit or PR.

**Why it happens**: You want to understand everything before touching anything. Perfectionism masquerading as thoroughness.

**Why it's wrong**: Shipping something small (even a README fix) builds trust, validates your local setup, and gives you confidence. Waiting too long makes the first PR feel even scarier.

**What to do instead**: Ship something — anything — by Day 5. The smaller the better.

> **Mantra**: *"A merged README fix on Day 5 > a perfect feature on Day 30."*

---

### Mistake Summary Table

| Mistake | Why It's Tempting | What To Do Instead |
|---------|-------------------|-------------------|
| Understand everything at once | Feel productive | Depth in 2–3 services |
| Not taking notes | Feel junior | 12-category system |
| Not asking questions | Fear of looking dumb | 30-minute rule |
| Pretending to understand | Social pressure | "Can you clarify X?" |
| Tools over domain | Tools feel safe | Domain first, tools on-demand |
| Suggesting changes early | Senior instincts | Private notes → suggest at Week 6+ |
| Comparing to previous company | Only frame of reference | Share patterns, not comparisons |
| Not shipping early | Perfectionism | Ship by Day 5 |

---

## 9. Reusable Templates

> Copy-paste these into your note-taking tool on Day 1.

---

### Template 1: Daily Checklist

```markdown
# Daily Checklist — [Date]

## 📝 What I Learned Today
- 

## 🚧 Blockers
- [ ] Am I stuck on anything?
- [ ] Did I ask for help?

## ❓ Questions for Tomorrow
| Question | Who to Ask |
|----------|-----------|
|          |           |

## 🗂️ Notes Updated
- [ ] Acronyms
- [ ] Services
- [ ] Architecture
- [ ] Other: ___

## 🌅 Tomorrow's #1 Goal
- 

## 🧠 Honesty: Something I'm pretending to understand?
- 
```

---

### Template 2: Weekly Review

```markdown
# Weekly Review — Week [#] ([Date Range])

## 🔧 Technical Progress
- Services I understand well: 
- Code paths I traced: 
- PRs shipped: 
- PRs reviewed: 

## 🏢 Domain Progress
- Domain concepts I learned: 
- Business workflows I understand: 
- New acronyms: 

## 🕳️ Gaps (Honest Assessment)

| Area                    | Confidence (1-10) | Action Needed          |
|-------------------------|--------------------|------------------------|
| Main service            |                    |                        |
| Local dev setup         |                    |                        |
| Deployment pipeline     |                    |                        |
| Domain knowledge        |                    |                        |
| Team dynamics           |                    |                        |
| Debugging ability       |                    |                        |

## 👥 People
- Had 1:1 with: 
- Should connect with next week: 
- Thanked: 

## 🤥 Still Pretending to Understand
1. 
2. 
3. 

## 🎯 Next Week's Top 3 Goals
1. 
2. 
3. 
```

---

### Template 3: Note-Taking Categories

```markdown
# Onboarding Notes — [Company Name]

## 📖 Business & Domain
<!-- What does the company do? Who are the users? Core product flows. -->

## 🔤 Acronyms & Terminology
| Term | Meaning | Context |
|------|---------|---------|
|      |         |         |

## 🏗️ Architecture Overview
<!-- Paste/draw diagram. Mark what your team owns. -->

## 🗃️ Services & Repos
| Service | Repo | Purpose | Stack | DB | Owner |
|---------|------|---------|-------|----|-------|
|         |      |         |       |    |       |

## 💻 Local Setup
<!-- Step-by-step commands that ACTUALLY work. -->
```bash
# Step 1: ...
# Step 2: ...
```

## 🚀 Deployment Flow
<!-- PR merge → ... → production. Include rollback steps. -->

## 👥 Team Map
| Name | Role | Owns/Knows | Best Contact |
|------|------|-----------|--------------|
|      |      |           |              |

## 📅 Recurring Meetings
| Meeting | Cadence | Purpose | My Role |
|---------|---------|---------|---------|
|         |         |         |         |

## ⌨️ Frequently Used Commands
```bash
# Run service
# Run tests
# Start dependencies
# View logs
# Connect to DB
```

## 🔧 CI/CD Flow
<!-- Pipeline stages, where configs are, how to debug failures. -->

## 🐛 Debugging Tips
| Problem | How to Debug |
|---------|-------------|
|         |             |

## 🔥 Known Incidents & Pitfalls
| What Broke | Root Cause | Fix | Still a Risk? |
|-----------|-----------|-----|---------------|
|           |           |     |               |
```

---

### Template 4: Questions to Ask

```markdown
# Questions to Ask — Onboarding

## 🔴 Ask This Week (Blocking or Critical)

| # | Question | Who to Ask | Status | Answer |
|---|----------|-----------|--------|--------|
| 1 |          |           | ⬜     |        |
| 2 |          |           | ⬜     |        |

## 🟡 Ask When Relevant (Not Urgent)

| # | Question | Who to Ask | Status | Answer |
|---|----------|-----------|--------|--------|
| 1 |          |           | ⬜     |        |

## 🟢 Figure Out Myself (Read Code/Docs)

| # | Question | Where to Look | Status | Answer |
|---|----------|--------------|--------|--------|
| 1 |          |              | ⬜     |        |

---

### Status Legend
- ⬜ Not asked yet
- 🔲 Asked, waiting for answer
- ✅ Answered
```

---

### Template 5: First Day Setup Tracker

```markdown
# Day 1 Setup Tracker

## Access & Accounts
- [ ] Email
- [ ] Slack (joined key channels: ___)
- [ ] Source control (GitHub/GitLab/Bitbucket)
- [ ] CI/CD dashboard
- [ ] Cloud console (AWS/GCP/Azure)
- [ ] Monitoring/logging (Datadog/Grafana/CloudWatch)
- [ ] Ticket board (Jira/Linear/Shortcut)
- [ ] VPN
- [ ] SSO / Okta
- [ ] Wiki / Confluence / Notion

## Dev Environment
- [ ] IDE installed and configured
- [ ] Main repos cloned
- [ ] Required SDKs installed (.NET, Node, etc.)
- [ ] Docker running
- [ ] Primary service runs locally
- [ ] Can hit at least one endpoint

## People
- [ ] Met manager
- [ ] Met onboarding buddy
- [ ] Know who to ping for quick Qs
- [ ] Know who the tech lead is

## Still Pending
| Item | Blocker | ETA |
|------|---------|-----|
|      |         |     |
```

---

## Final Thought

> The engineers who ramp up fastest at new companies aren't the ones who are smartest. They're the ones who are **most systematic**. They take notes. They ask early. They ship small. They don't pretend.

> You already have the technical skills. What you need is a **system for acquiring context**. That's what this handbook gives you.

> **Go build trust. Ship early. Learn the domain. The rest follows.**
