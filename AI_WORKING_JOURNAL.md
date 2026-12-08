# AI Working Journal — claims-platform

A running log of how AI was directed, challenged, and overridden during the build. Not polished by design.

## Brief (summary)

Build a claims platform for an insurer handling **motor and property claims across six markets**. Today claims arrive by phone/email, staff work from shared inboxes and spreadsheets, and managers have no real-time view of outstanding claims or liability exposure.

**Users (one shared Angular app):**
- **Claimants** — report an incident, track their claim, provide additional information when asked, receive decisions.
- **Claims staff** — pick up incoming claims, review and assess, progress to settlement or rejection, see team workload and performance.

**Tech (preferred):** Angular frontend; C#/.NET or Java/Spring Boot backend; REST/HTTP and Kafka (choice of what uses which must be justified). Everything else is our call.

**Approach:** Backend first — that's where most time should go. Frontend if time permits. Deliberately underspecified: we decide entities, service boundaries, sync vs event-driven, API contract ownership, async handling across tiers, workload views, and liability exposure.

**Deliverables:** Git repo with meaningful commit history; app runnable locally; this journal; supporting docs as appropriate.

**Constraints:** Target 2–3 hours, hard cap 5 hours. No public hosting. No client proprietary information or branding.

---

## Entry template

```markdown
### <YYYY-MM-DD HH:MM> — <Task>

**My prompt:**
> ...

**What AI proposed:**
- ...

**What I accepted:**
- ...

**What I challenged:**
- ...

**What I overrode and why:**
- ...
```

---

## Entries

### 2026-12-08 — Project setup: working rules and journal

**My prompt:**
> Read docs/BRIEF.md. Don't write code yet. Create CLAUDE.md (5-hour cap, backend priority, no client branding, no public hosting, small vertical slices with plan-then-approve, test + commit after each slice, 2 options before big decisions, challenge my ideas) and AI_WORKING_JOURNAL.md with a brief summary and entry template. Commit both.

**What AI proposed:**
- CLAUDE.md and this journal as specified.
- Flagged that `docs/BRIEF.md` contains the client's name verbatim, which conflicts with the no-branding rule if committed.

**What I accepted:**
- Option 1: redact the client name from `docs/BRIEF.md` (replaced with "An insurer's APAC business" / "client") and commit it, so the repo keeps the original requirements.

**What I challenged:**
- 

**What I overrode and why:**
- 
