# AI Working Journal — claims-platform

## Task summary

An insurer handling motor and property claims across six markets needs a platform to replace phone, email, shared-inbox and spreadsheet processes. One Angular app serves two actor types: claimants, who report incidents, track their claims, supply additional information on request and receive decisions; and claims staff, who pick up incoming claims, review and assess them, progress them to settlement or rejection, and view team workload and performance, giving managers a real-time view of outstanding claims and liability exposure. The preferred stack is Angular with C#/.NET or Java/Spring Boot, using REST and Kafka in an explainable split. The backend is the priority, with a 2–3 hour target and a 5-hour hard cap. Deliverables are a git repo with meaningful history, a locally runnable app, this journal and supporting docs, with no public hosting and no client names, branding or proprietary material. Entities, service boundaries, data model and sync versus event-driven design are open decisions that must be defensible.

---

## Entry template

```markdown
### <YYYY-MM-DD> — <Task>

**Date:** 
**Task:** 

**My prompt:**
> 

**What AI proposed:**
- 

**What I accepted:**
- 

**What I challenged:**
- 

**What I overrode and why:**
- 
```

---

## Entries

### 2026-12-08 — Planning with Claude in chat (before coding)

**Date:** 2026-12-08
**Task:** Understand the take-home brief, plan the approach, and draft a prompt sequence for building it.

**My prompt:**
> I asked Claude in chat to analyse the take-home brief and a public repo's journal and write step-by-step prompts for this tool.

**What AI proposed:**
- A breakdown of the deliverables.
- A phase-by-phase plan.
- Draft prompt templates for this tool.

**Reference material:**
- I also read a publicly available repo from someone else who did the same assessment, for its structure and ideas only. No code was copied, and anything I use from it will be flagged in the relevant journal entry.

**What I accepted:**
- The slice-by-slice approach, contract-before-code, and logging the journal after every step.

**What I challenged:**
- I pushed back on microservices, because several services plus Kafka plumbing would take the time meant for domain logic and tests. I argued for one app with internal modules.
- I also noticed the chat had not given decisions for the client-name entry.

**What I overrode and why:**
- Nothing yet.

### 2026-12-08 — Project setup: working rules, journal and problem statement

**Date:** 2026-12-08
**Task:** Set up the AI working rules and this journal, and replace the redacted brief with a neutral problem statement.

**My prompt:**
> Read docs/PROBLEM.md. Don't write code yet. Create CLAUDE.md (5-hour cap with backend first, no client name or branding anywhere, no public hosting and local docker compose run, small vertical slices with plan-then-approve, tests and my OK before each commit, 2 options before big decisions, challenge my ideas) and AI_WORKING_JOURNAL.md with a neutral one-paragraph summary and an entry template. Then commit both.
>
> Follow-up: commit the deletion of docs/BRIEF.md and the new docs/PROBLEM.md as one commit, show what's staged first, confirm no client name appears in docs/PROBLEM.md, and stage nothing else.

**What AI proposed:**
- CLAUDE.md with the requested rules, plus two additions: a rule against committing absolute local paths, and a rule to log decisions in this journal.
- This journal with a neutral task summary and the entry template.
- Committing only the two requested files first, and offering the BRIEF.md to PROBLEM.md swap as a separate commit.
- Before that commit: staging only the two doc paths, showing `git status`, and searching docs/PROBLEM.md for the client name (no match).

**What I accepted:**
- Your CLAUDE.md rules, including the extra rule against committing absolute local paths. I hadn't thought of it, and it stops the client name leaking through the parent folder name.
- The rule to log decisions in this journal.
- Committing the two requested files separately from the BRIEF.md to PROBLEM.md swap, so each commit is one logical change.

**What I challenged:**
- Nothing in this step.

**What I overrode and why:**
- See "Removing the client name and branding" below.

### 2026-12-08 — Removing the client name and branding

**Date:** 2026-12-08
**Task:** Keep the repo free of the client's name, logos and proprietary material, as the brief requires.

**My prompt:**
> Never include any client name, logo, branding or proprietary wording anywhere (code, docs, comments, seed data). Project name is "claims-platform".

**What AI proposed:**
- In my earlier planning chat (see "Planning with Claude in chat" above): the neutral name "claims-platform", the no-client-wording rule, and a final scan before submission.
- In this session: turned my rule into CLAUDE.md, and added on its own a rule against committing absolute local paths, because the folder this repo sits in is named after the client.

**What I accepted:**
- The absolute-path rule the AI added, because the parent folder name contains the client name.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Replaced the earlier redacted docs/BRIEF.md with a neutral docs/PROBLEM.md paraphrase, because even a redacted copy of the brief is still the client's material.
