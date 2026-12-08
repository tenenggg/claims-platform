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

### 2026-12-08 — Assumptions and open questions

**Date:** 2026-12-08
**Task:** Summarise the problem statement, list assumptions on the underspecified parts, questions for the hiring panel, and what's out of scope, then record the approved version in docs/ASSUMPTIONS.md.

**My prompt:**
> Summarise docs/PROBLEM.md in your own words. List your assumptions on claim types, the six markets, roles, performance, liability exposure and settlement, marking each "confirm / change". List questions for the hiring panel and what's out of scope for a 5-hour build. Don't decide for me.
>
> Follow-up: write docs/ASSUMPTIONS.md with my corrections to C3, C4, M3, L4 and S4, everything else confirmed, plus the panel questions, the out-of-scope list and an "Open until the panel answers" section.

**What AI proposed:**
- A summary of the problem, and a flag that the brief names two actor types but also mentions managers.
- 27 assumptions across claim types, markets, roles, lifecycle, performance, liability exposure and settlement.
- 11 questions for the hiring panel and an out-of-scope list.
- Pushback: liability exposure (E1) is the assumption with the most consequences, the manager role (R3) should be settled early, and Kafka needs a convincing reason in a single app with internal modules.

**What I accepted:**
- The AI's assumption list as the baseline, the reserve-based exposure model (E1), and the cuts to M3, C3, C4 and L4 that came from the planning chat.

**What I challenged:**
- Nothing beyond the overrides above.

**What I overrode and why:**
- Narrowed M3, C3, C4 and L4 to protect the 5-hour cap: one market per officer (no link table), one line-specific field per claim type, no policy table, and no notification entity. Each cut removes a table or feature that would take time from domain logic and tests.

### 2026-12-08 — Architecture decisions

**Date:** 2026-12-08
**Task:** Choose the architecture for a 5-hour build on C#/.NET, Angular, REST and Kafka, and record it in docs/ARCHITECTURE.md.

**My prompt:**
> Propose the architecture for a 5-hour build using C#/.NET + Angular + REST + Kafka. For each decision give 2 options, pros/cons, and your recommendation in plain language I can defend in an interview. Don't make the choice for me. Cover service boundaries, database, core entities, the claim state machine, sync REST vs async Kafka (direct publish vs transactional outbox), concurrency and duplicate submissions, auth and roles, libraries, local dev, and what to cut.

**What AI proposed:**
- Two options per decision with pros, cons and a recommendation: modular monolith, PostgreSQL, transactional outbox, optimistic concurrency, idempotency key, dev-login JWT, the library list, and Docker Compose for infrastructure only.
- A conflict: with P3 as written (dashboards calculated on request), nothing in the app would consume Kafka. Proposed an Insights module fed by Kafka events in the same process, with a SQL fallback at the 3-hour checkpoint.
- Three open questions: manager market scope, rejecting while info is requested, and which claims a manager can reassign.
- A slice plan of about 4h20m for the backend.

**What I accepted:**
- Modular monolith with Kafka-fed Insights (changes P3), PostgreSQL, transactional outbox, dev-login JWT.
- The recommendations on concurrency, duplicate submissions, libraries and local dev.
- Managers see all six markets; officers can reject while info is requested (changes L1); managers reassign only claims under review or waiting for info.
- Kafka-fed Insights projections for the dashboards (the P3 change), which the AI proposed after pointing out that my confirmed P3 left Kafka with no consumer.

**What I challenged:**
- Nothing in this step. My main push, one app with internal modules instead of separate services, was settled earlier in the planning chat and is logged in Entry 0.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — API contract

**Date:** 2026-12-08
**Task:** Add an API contract to docs/ARCHITECTURE.md: every REST endpoint grouped by role, with method, path, who may call it, request and response shapes, and error codes.

**My prompt:**
> Add to docs/ARCHITECTURE.md an API contract section: every REST endpoint grouped by role (claimant, officer, manager), with method, path, who may call it, request and response shape, and the error codes it can return (400 validation, 403 wrong role, 404, 409 invalid state or version conflict). No code. Wait for my approval.
>
> Follow-up: "OK", then "add it, just okey with everything".

**What AI proposed:**
- 22 endpoints in four groups (public/shared, claimant, officer, manager), shared shapes, validation rules and error conventions, with 404 for claims the caller may not see.
- Five follow-up points:
  - Officers should see workload and performance for their own market, because the brief says claims staff see them.
  - A daily performance table so the period filter works.
  - Rejecting a reused idempotency key with a different body.
  - Recording that claimants choose the market on submit.
  - Pointing the Libraries row at this section instead of docs/API.md.

**What I accepted:**
- The contract as drafted, and all five follow-up changes (new assumptions M5 and R5).

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Consolidating decisions and scope

**Date:** 2026-12-08
**Task:** Record every decision made so far, with alternatives and reasons, and one list of what's deliberately not being built.

**My prompt:**
> Write docs/DESIGN.md with each decision, the alternatives rejected, and the reason. Include a "Deliberately not building" section. Log it and commit.
>
> Follow-up: B, and use the decisions already recorded. Don't create DESIGN.md. Expand the Decisions table in ARCHITECTURE.md, merge both out-of-scope lists into one "Deliberately not building" section there, and replace the list in ASSUMPTIONS.md with a pointer. Don't change any decision.

**What AI proposed:**
- Flagged that a separate DESIGN.md would repeat the Decisions table and both out-of-scope lists, so the copies would drift apart.
- Two options: A, make DESIGN.md the single decision record and have ARCHITECTURE.md link to it (recommended); B, no new file, expand ARCHITECTURE.md instead.

**What I accepted:**
- The AI's point that a separate DESIGN.md would drift from ARCHITECTURE.md.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Chose option B (no new file) over the AI's recommended option A, to keep the decisions in one document.
- Dropped my earlier plan to write a separate DESIGN.md.

### 2026-12-08 — Tightening the API contract

**Date:** 2026-12-08
**Task:** Check whether the API contract in docs/ARCHITECTURE.md is complete, and fill the gaps.

**My prompt:**
> Does docs/ARCHITECTURE.md have the full API contract yet (every endpoint with method, path, role, request and response shapes, and error codes)?
>
> Follow-up: make fixes 1 to 6 and the /api prefix correction with my decisions (history action enum, approval note in history, actor shape for reserve changes, null average and inclusive UTC dates, UUID route constraint, 404 for dev endpoints outside Development). Leave the officer closed-claims list out of scope, and note that Kafka payloads are defined in the outbox slice.

**What AI proposed:**
- An audit: all 22 endpoints had every column, but six details were left to guess, the "Auth and roles" section had the wrong dev-login path, officers had no list of their closed claims, and Kafka event payloads weren't defined yet.
- No extra history action values: every lifecycle action maps to one of the ten. A reserve change now also writes a history row.

**What I accepted:**
- All seven fixes from the AI's audit, and the decision to leave officer closed-claims out of scope.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 0: solution skeleton, local infrastructure and health check

**Date:** 2026-12-08
**Task:** Build the solution skeleton, Docker Compose for PostgreSQL and Kafka, a health endpoint and a Testcontainers test harness.

**My prompt:**
> Slice 0 with the default scope: solution skeleton, Compose, health endpoint, test harness. Don't touch domain, auth, Kafka code, Angular, or docs except the README. Tests: health returns 200 with a real Postgres, 503 when the database is unreachable, and an unknown route returns 404 problem details. Plan first and wait for approval.

**What AI proposed:**
- A plan: one API project with module folders added as slices need them, Postgres on host port 5433 because 5432 was already in use, Kafka 4.x in KRaft mode, and a health check that queries the database (adding 503 to the health row of the API contract).
- During the build:
  - Pinned the Microsoft packages to 10.0.15, because the newest versions target .NET 11.
  - Turned off Kafka's automatic topic creation, because the app creates the topic in slice 4.
  - Ran the tests in a "Testing" environment so local settings can't leak in.
  - Flagged that test output includes the API's logs.

**What I accepted:**
- The plan and all the choices made during the build.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 1: dev auth, seed data and claim submission

**Date:** 2026-12-08
**Task:** Dev-login auth, seed data, and a claimant submitting and reading a claim, with idempotent submission.

**My prompt:**
> Continue with slice 1. Keep the plan and commit stops. Approved the plan as proposed.

**What AI proposed:**
- Plan:
  - Endpoints: dev-users, dev-login, reference-data, submit, mine, and `GET /api/claims/{id}` with separate claimant and staff views.
  - One EF Core context for Claims and Identity, a database sequence for claim references, and generic seed data with fixed ids.
  - JWT auth with one policy per role. Dev login is switched on by a config flag.
  - Rules:
    - "Not in the future" is judged in the market's time zone.
    - Money is > 0 with at most 2 decimals.
    - Idempotency uses a request hash, and a race on the same key is handled like a repeat.
    - Fixed lists of incident types and rejection reasons.
  - A unit test project for the validator and the request hash.
- During the build:
  - Downgraded Npgsql to 10.0.4 to match the EF Core provider.
  - Used plain FluentValidation, because the validator is created per request.
  - Shared one database connection setup between EF Core and the health check.
  - Used CAD instead of JPY for the sixth market, to fit the 2-decimal money rule.
  - Had the tests share one migrated API and show only warning logs.
  - Used time-sortable UUID v7 ids.
  - Ignored the field that doesn't belong to the claim's line.
  - Pinned dotnet-ef 10.0.15 in a tool manifest.

**What I accepted:**
- The plan and all the choices made during the build, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 2: officer queue, pick-up, state machine and concurrency

**Date:** 2026-12-08
**Task:** Officer queue and assigned list, picking up a claim, the claim lifecycle as a transition table, and optimistic concurrency.

**My prompt:**
> Approved the slice 2 plan as proposed.

**What AI proposed:**
- Plan:
  - `GET /api/claims/queue`, `GET /api/claims/assigned` and `POST /api/claims/{id}/pick-up`.
  - The full lifecycle table from ARCHITECTURE.md written as data, with only pick-up wired up now.
  - A row version mapped to Postgres `xmin`, with lifecycle and concurrency failures mapped to 409 `invalid_transition` and `concurrency_conflict`.
  - Tests: every transition in the table; a database-level stale-save test; a two-officer race over HTTP.
- During the build:
  - Edited the `xmin` migration by hand to be empty, because `xmin` is a Postgres system column that already exists.
  - The assigned list is ordered oldest first.
- Bugs found and fixed:
  - **History rows were saved as updates.** EF Core assumed application-set ids were database-generated, so new history rows were treated as existing ones. Ids are now marked as set by the application.
  - **The API failed on its second start (a slice 1 bug).** The database user `claims` shares its name with the `claims` schema, so after the first start EF looked for its migration history in the wrong schema and re-ran every migration. The history table is now pinned to `public`; the test database uses the same user and name as Compose; a restart test proves the fix. The empty stray history table left in the local Compose database was dropped.

**What I accepted:**
- The plan, the build choices and both fixes, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 3: info requests, reserve, decisions, assignment and manager search

**Date:** 2026-12-08
**Task:** The rest of the claim lifecycle (request and provide info, reserve changes, approve, reject, settle, assign and reassign), plus the manager's claim search and officer list.

**My prompt:**
> Approved the slice 3 plan, including the two manager endpoints that no slice had covered.

**What AI proposed:**
- Plan:
  - Seven action endpoints, each a method on the claim that uses the slice 2 transition table.
  - A `reserve_changes` table.
  - 404 when the caller can't see the claim, 403 when they can see it but may not act.
  - Rules:
    - Approve, reject and settle also record reserve changes.
    - A same-amount reserve update is a 400.
    - Assigning to the current officer is a 400.
    - Reassignment notes name both officers.
    - Unknown search filters are a 400, and page size is capped at 100.
  - Added `GET /api/claims` (search) and `GET /api/officers`. They're in the API contract but no slice covered them, and a manager needs the officer list to assign claims.
- During the build:
  - Split the claim endpoints into three files.
  - A fixed order of checks: request shape (400), visibility (404), permission (403), status (409), claim rules (400).
  - Approving at the current reserve writes no reserve-change row.
  - The paged response type is named `PagedResult<T>` in code; the JSON shape is unchanged.
- Bug found and fixed:
  - The internal rejection note leaked to claimants through the `rejected` history entry. The claimant view now hides that note and keeps the reason code and label.

**What I accepted:**
- The plan, the build choices and the fix, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 4: transactional outbox and Kafka publisher

**Date:** 2026-12-08
**Task:** Write a domain event for every claim change into an outbox table in the same transaction, and publish it to Kafka from a background publisher.

**My prompt:**
> Approved the slice 4 plan.

**What AI proposed:**
- Plan:
  - Each claim action raises a domain event. `AppDbContext.SaveChanges` writes pending events to `outbox_messages` in the same transaction as the claim change.
  - One payload shape for all events: an envelope (`eventId`, `eventType`, `version`, `occurredAt`, `claimId`) plus a snapshot of the claim with the values from before the change. No free text goes on the topic.
  - A background publisher sends unpublished rows in order to `claims.events` (3 partitions), keyed by claim id, with an `eventType` header, an idempotent producer and `acks=all`.
  - The payload table and a single-instance note go into ARCHITECTURE.md.
- During the build:
  - The claim number is taken from the database sequence before saving, so the ClaimSubmitted event already carries the claim reference.
  - Config flags `Kafka:Enabled` and `Kafka:PublisherEnabled`, so tests without Kafka still run.
  - Integration tests use a Kafka Testcontainer, with a separate topic per test.
- Design change during the build:
  - The first design counted every failure toward the 5-attempt limit, so a short Kafka outage would have dropped events. Now only failures caused by the message itself count. Transient failures (broker down, timeouts, unknown topic) retry without limit.
  - The publisher creates the topic on first use instead of at startup, so the API starts and accepts claims when Kafka is down.
  - The publisher stops a batch at the first failure, so events for one claim are never sent out of order.
- Bugs found and fixed:
  - EF treated the pending-events list as a relationship. It's now ignored in the model.
  - The test consumer subscribed before the topic existed. It now waits until the topic is available.
- Smoke test against Compose: a submitted claim's event reached `claims.events` with the right key, header and payload.

**What I accepted:**
- The plan, the build choices, the design change and the fixes, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 5: Insights consumer and dashboards

**Date:** 2026-12-08
**Task:** Keep the dashboard read tables up to date from `claims.events`, and serve the workload, performance and exposure dashboards from them.

**My prompt:**
> Approved the slice 5 plan.

**What AI proposed:**
- Plan:
  - A Kafka consumer in the same process (group `insights`, starting from the earliest message, manual offset commits) that applies each event to read tables in an `insights` schema: officer workload, market exposure and officer daily performance.
  - Each event carries the claim's state before and after the change, so the claim is moved from its old bucket to its new one. Insights never reads the claims tables.
  - The event id is stored in the same transaction as the read-table changes, so a redelivered event is counted once. The offset is committed only after that transaction.
  - Endpoints as in the API contract: officers see their own market only, exposure is manager-only, and `from` after `to` is a 400.
  - "Rebuilding the dashboard tables if they drift" is listed under "Deliberately not building" rather than built.
- During the build:
  - One database context with a separate `insights` schema, instead of a separate Insights context. Two contexts would mean two sets of migrations.
  - Insights tables store the market code, not the market id, because the events carry the code.
  - The exposure response is one object, `{items, totalsByCurrency}`. The contract row is updated to say so.
  - Workload and performance list every officer in the market, including officers with nothing open.
  - If the database is down, the consumer goes back to the same message and retries. An unreadable message or an unknown payload version is logged and skipped.
  - A `Kafka:ConsumerEnabled` setting, so tests without Kafka still run.
- Found in the smoke test:
  - After the API is force-killed, its consumer stays in the group for about 45 seconds, so a quick restart pauses the dashboards for that long. A normal shutdown doesn't. Documented rather than changed.
  - With the API running, a new claim reached the dashboard in about 0.8 seconds.
- A test fix: one test's decision time crossed midnight into the next day. The test now uses a time that stays on the queried date.

**What I accepted:**
- The plan, the build choices and the documented restart pause, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 6: README, docs and pre-submission checks

**Date:** 2026-12-08
**Task:** Make the repo ready for a reviewer: a README that takes them from clone to a full claim lifecycle, docs that match the code, and the pre-submission checklist from CLAUDE.md.

**My prompt:**
> Approved the slice 6 plan.

**What AI proposed:**
- Plan:
  - README: seeded users and markets, a full curl walkthrough (submit, pick up, request and provide info, reserve, approve, settle, then the dashboards), a short diagram of the event flow, the project layout, test notes and troubleshooting.
  - Check the API contract in ARCHITECTURE.md against the routes in the code, and add a status column to the build plan.
  - Run the checklist: scan tracked files and the full git history for the client name, branding and absolute paths; then clone the repo fresh and use only the README commands.
- Results:
  - All 22 routes in the code match the API contract.
  - The scans found nothing in files, commit contents, commit messages, author fields or file names. The deleted brief in history is the redacted version.
  - The fresh clone started on an empty database, the walkthrough ran a claim from Submitted to Settled, and all tests passed from the clone.
- Bugs found by the fresh-clone check and fixed:
  - The walkthrough's idempotency key used tools that Git Bash on Windows doesn't have, so the submit was rejected. It now falls back to `/dev/urandom`.
  - The walkthrough read the dashboards before the events arrived. It now waits 2 seconds first.
- Noted: the compose file pins the project name, so a second copy of the repo on one machine shares the database volume. The fresh-clone check used its own project name to get an empty database.

**What I accepted:**
- The plan, the README and doc changes and the two fixes, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Slice 7: Angular frontend

**Date:** 2026-12-08
**Task:** A web app for the three roles on top of the finished API: claimants report and track claims, officers work their queue and claims, managers see the dashboards and assign claims.

**My prompt:**
> More than 90 minutes were left, so I asked for the full frontend including the manager dashboard. For the two decisions (styling, and how the app reaches the API) I asked "what u recommend" and went with the recommendations.

**What AI proposed:**
- Plan:
  - An Angular app in `web/` (standalone components, signals) with dev sign-in, the claimant's list, submit form and claim page, the officer's queue, assigned list, claim actions and market dashboard, and the manager's dashboard (refreshing every 15 seconds), claim search and assignment.
  - Decision 1, styling: plain CSS (recommended) or Angular Material. Plain CSS is quicker and has nothing to set up; Material looks more polished but costs theme setup and a dependency.
  - Decision 2, API access: the Angular dev server proxies `/api` to the API (recommended), or CORS in the API. The proxy needs no backend change; CORS is closer to a separate deployment but changes the backend.
  - The buttons shown on a claim mirror the API's lifecycle rules, and a 409 offers a reload. The submit form makes one idempotency key per form, so a double submit can't create two claims.
- During the build:
  - Angular 21.2 instead of 22, because Angular 22 needs a newer Node than the machine had. Upgrading Node on the machine was the alternative.
  - Removed the generated Angular logo favicon, because the rules ban logos.
  - Unit tests (Vitest): which actions each role gets per status, sign-in and route guards, the submit form's line-specific field, and error messages.
  - A smoke test in headless Chrome against the real API and Kafka: a claimant submits, Officer B1 picks up, approves and marks it paid, the officer and manager dashboards show the right sections, and a wrong-role URL redirects. The script is kept outside the repo because it uses machine-specific paths.
- Found and fixed:
  - A template loop variable named `line` hid the component's `line` signal and broke the build. Renamed.
  - ARCHITECTURE.md said the logs carry a correlation id, which was never built. The doc now says so and notes that error responses carry a `traceId`. This was missed in slice 6's docs check.

**What I accepted:**
- The plan with both recommendations (plain CSS, dev-server proxy), the build choices and the fixes, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — Review: weak spots, breaking tests and fixes

**Date:** 2026-12-08
**Task:** Review the finished system with fresh eyes, write tests that try to break its weakest spots, fix what fails, and check the whole flow end to end against the running stack.

**My prompt:**
> Review what we built with fresh eyes. List the 10 weakest spots: race conditions, missing validation, authorization gaps, event loss, N+1 queries. Then write tests that try to break each one, run them, and fix what fails. Show me before/after. Do an end-to-end check against the running stack: submit a claim as a claimant, pick it up and request info as an officer, respond as the claimant, settle it, then check the insights numbers. Give me the exact curl commands (or Swagger steps) so I can repeat it by hand.

**What AI proposed:**
- Ten weak spots, each with a test in `WeakSpotTests`:
  1. Race: the Insights projector read and rewrote counters, so two events at once could lose an update. **Failed** (3 expected, 2 counted).
  2. Event loss: two events creating the same new Insights row at once; the clash was treated as a duplicate and one event was dropped. **Failed.**
  3. Validation: a reserve too big for the database column returned a 500. **Failed.**
  4. Validation: no length limits on location, policy number, registration or address. **Failed** (the claim was saved).
  5. Validation: a huge page number overflowed the offset and returned a 500 (smaller huge pages silently read the wrong offset). **Failed.**
  6. Race: 10 concurrent submits with one idempotency key. Held: one claim, one event.
  7. Race: approve and reject at the same moment. Held: one winner, and the status, reserve and events all agree.
  8. Authorization: 26 calls by the wrong role, market, officer or claimant. Held: all refused, nothing changed.
  9. Event loss: concurrent reserve changes. Held: events = committed changes = reserve rows.
  10. N+1: query counts for list and detail endpoints. Held: unchanged as the data grew.
- Fixes:
  - The projector now writes with atomic SQL upserts (add a delta), inserts the event id first in the same transaction, and touches rows in a fixed order. This also makes several consumer instances safe.
  - A maximum on reserve and approve amounts that fits the column.
  - Length limits on submitted claim fields (200, 50, 20, 200), matching the web form.
  - The paging offset is worked out in 64 bits, and a page past the end is empty.
- Found while re-running: the Kafka Insights test picked up other tests' unpublished events and only passed by test order. It now marks older outbox rows as published before it starts.
- End-to-end check against Compose: a claim in MKT-C went from Submitted to Settled. While it was waiting for information, the dashboards showed it as InfoRequested with GBP 1,800 exposure. After settlement it left workload and exposure, and performance gained one approved and one closed. The database confirmed all six events were published and projected. The curl commands and Scalar steps were given for repeating it by hand.
- ARCHITECTURE.md updated with the field limits, the reserve maximum and how the projector writes.

**What I accepted:**
- The ten weak spots, the tests, the fixes and the test-isolation fix, as listed above. I asked for the fixes in the prompt, so they were made without a separate plan stop; the commit waited for my OK.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.

### 2026-12-08 — README completion, final checks and panel preparation

**Date:** 2026-12-08
**Task:** Make sure the README covers everything a reviewer needs, re-check branding and the fresh clone, and prepare answers to likely panel questions.

**My prompt:**
> If already done, it's okay; if not, do it: (1) README with what it is, a Mermaid architecture diagram, how to run locally, how to run the tests, the end-to-end demo script, what's built, what's deliberately left out and what I'd do with more time, with no "production-grade" claims; (2) check for client branding or proprietary wording; (3) check a fresh clone starts with the README commands; (4) 15 likely panel questions about my decisions, answered as I'd have to answer them.

**What AI proposed:**
- Status check first: the README already had the run, test and demo sections. Missing were a Mermaid diagram (it was ASCII), "What's built", a "Deliberately left out" summary and "With more time". The branding scan and fresh clone had already passed at the latest commit.
- README: replaced the ASCII diagram with Mermaid and added the three sections. Renamed the curl walkthrough to "End-to-end demo with curl". No "production-grade" wording anywhere.
- Re-ran the README demo against the live stack after the edit (Submitted to Settled), and re-scanned for branding and absolute paths (clean). The Mermaid diagram wasn't rendered locally; it uses only standard syntax and should be checked once on GitHub.
- 15 panel questions with answers, given in chat and not added to the repo. It pointed out that the "why 2 services" question doesn't match what was built: one API with modules (decision 1), with Insights fed only by Kafka so it could be split later.

**What I accepted:**
- The README changes and the checks, as listed above.

**What I challenged:**
- Nothing.

**What I overrode and why:**
- Nothing.
