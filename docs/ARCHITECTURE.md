# Architecture

How claims-platform is built and why. It builds on [ASSUMPTIONS.md](ASSUMPTIONS.md) and is sized for a 5-hour build, backend first.

## Overview

```
Angular app ──REST──▶ ASP.NET Core API (modular monolith)
                       ├─ Identity module   dev-login JWT, seeded users
                       ├─ Claims module     commands, state machine, outbox ──▶ PostgreSQL (schema: claims)
                       │                                         │
                       │                       outbox publisher  ▼
                       │                                   Kafka topic: claims.events
                       │                                         │
                       └─ Insights module   ◀── consumer ────────┘  projections ──▶ PostgreSQL (schema: insights)
```

- One deployable API, split into modules. The only link from Claims to Insights is Kafka events.
- One PostgreSQL database, with a schema per module.
- The Angular app talks to the API over REST only.

## Decisions

| # | Decision | Chosen | Alternative considered | Why |
|---|---|---|---|---|
| 1 | Service boundaries | Modular monolith with an event-fed Insights module | Separate claims-service and insights-service | One developer and a 5-hour cap: one process to run, debug and test. Insights only receives events, so Kafka is the seam where a split would happen. Extracting Insights later is a deployment change, not a redesign. |
| 2 | Database | PostgreSQL | MySQL 8; MongoDB | Claims data is relational and transactional. A claim change, its history, its reserve change and its outbox event commit together. Postgres provides foreign keys, check constraints, partial unique indexes and a row version (`xmin`) for optimistic locking. A document store fits single-claim reads, not the cross-claim reporting managers need. |
| 3 | Sync vs async | REST for commands and queries; Kafka for domain events | Commands over Kafka | A user waiting for an answer needs request/response. Events record facts that already happened, for consumers the claims module shouldn't need to know about. |
| 4 | Event publishing | Transactional outbox + background publisher; idempotent consumer | Direct publish after commit | Direct publish writes to two systems with no shared transaction, so an event can be lost or sent for a change that rolled back. The outbox writes the event in the same transaction. Delivery is at-least-once, so consumers ignore events they've already processed. |
| 5 | Concurrent officers | Optimistic concurrency (EF Core token on `xmin`) + state machine check | Pessimistic lock / conditional UPDATE | Conflicts are rare, so no locks are held. The second writer gets a clear 409. It covers every command without hand-written SQL. |
| 6 | Duplicate submission | `Idempotency-Key` header + unique index on (claimant, key) | Content-based dedupe | Exact and safe under retries. A repeat with the same body returns the original claim; the same key with a different body is rejected. Content matching can block a genuine second claim or miss a duplicate with a typo. |
| 7 | Auth | Dev-login endpoint issuing a signed JWT | Fake user-id header | Uses the standard ASP.NET Core auth pipeline and policies. A real identity provider replaces the dev-login endpoint through configuration. |
| 8 | Local dev | Docker Compose for PostgreSQL and Kafka; API and web app run directly | Everything in Compose | Fast inner loop with a debugger. Matches the "docker compose plus simple run commands" requirement. |
| 9 | Manager scope | Managers see and act across all six markets (no MarketId) | Managers limited to their own market | The brief's problem is that managers have no real-time view of outstanding claims and exposure across the business. Dashboards can still filter by market. |
| 10 | Reject while info requested | An assigned officer can reject from InfoRequested as well as UnderReview | Reject only from UnderReview (L1 as first written) | Otherwise a claimant who never replies keeps the claim open forever, and its reserve keeps counting toward exposure. |
| 11 | Who can be reassigned | Managers reassign only claims in UnderReview or InfoRequested | Also allow reassigning Approved claims | Reassignment spreads work that's still in progress. An approved claim only needs marking paid, and keeps the officer who approved it. |
| 12 | Officer access to insights | Officers see workload and performance for their own market; exposure is manager-only | Dashboards for managers only | The brief says claims staff see team workload and performance. |
| 13 | Performance over a period | One projection row per officer per day (`OfficerDailyPerformance`) | Running totals per officer, reporting all-time figures only | Running totals can't be filtered by date, and P2 measures performance over a period. |
| 14 | Reused idempotency key | Store a hash of the request body: same key and body returns the original claim; same key with a different body returns 409 | Return the original claim without comparing bodies | Catches client bugs that reuse a key for a different claim, instead of silently returning the wrong one. |
| 15 | Market of a claim | The claimant chooses the market when submitting (M5) | Take the market from the claimant's profile | Only officers have a market (M3); claimants don't. |
| 16 | Where the API contract lives | The API contract section of this doc, agreed before coding; the generated OpenAPI is published | A separate `docs/API.md`, or a hand-written `openapi.yaml` first | One design document, and no second spec to keep in sync with the code. |

**Fallback:** if the outbox and Kafka publisher aren't done by the 3-hour mark, dashboards query the claims tables directly and the Insights consumer is cut.

## Entities

| Entity | Fields | Notes |
|---|---|---|
| Market | Id, Code, Name, Currency, TimeZone | Six seeded rows with generic names |
| User | Id, DisplayName, Email, Role (Claimant / Officer / Manager), MarketId | MarketId is required for officers, null for claimants and managers (managers see all markets) |
| Claim | Id, Reference, ClaimantId, MarketId, Line (Motor / Property), IncidentType, IncidentDate, Description, Location, AmountClaimed, Currency, PolicyNumber, VehicleRegistration?, PropertyAddress?, Status, AssignedOfficerId?, CurrentReserve, ApprovedAmount?, RejectionReasonCode?, RejectionNote?, SubmittedAt, DecidedAt?, SettledAt?, IdempotencyKey, RequestHash, row version (`xmin`) | Currency is copied from the market at submission |
| ClaimStatusHistory | Id, ClaimId, Action, FromStatus, ToStatus, ActorUserId, ActorRole, Note, OccurredAt | Carries info request text, claimant replies and the approval note. Reassignments and reserve changes are logged here without a status change |
| ReserveChange | Id, ClaimId, OldAmount, NewAmount, Reason, ActorUserId, OccurredAt | Records every reserve change (each one also gets a `reserve_changed` history row) |
| OutboxMessage | Id (= event id), Type, Key (claim id), Payload (jsonb), OccurredAt, PublishedAt?, Attempts, LastError? | Written in the same transaction as the claim change |
| OfficerWorkload *(insights)* | MarketCode, OfficerId, Status, OpenCount | Current state, updated from events. Unassigned Submitted claims are counted under an empty officer id |
| OfficerDailyPerformance *(insights)* | OfficerId, MarketCode, Date, ClosedCount, ApprovedCount, RejectedCount, DecisionCount, TotalDecisionSeconds | One row per officer per day, so performance can be filtered by period (P2). Closed = Settled or Rejected; decision = Approved or Rejected |
| MarketExposure *(insights)* | MarketCode, Line, Status, Currency, ReserveTotal, ClaimCount | Updated from events; open statuses only |
| ProcessedEvent *(insights)* | EventId, ProcessedAt | Makes the consumer idempotent |

Relationships: Market 1–* Claim · Market 1–* User (officers) · Claimant 1–* Claim · Officer 0..1–* assigned Claim · Claim 1–* ClaimStatusHistory · Claim 1–* ReserveChange.

## Claim lifecycle

```
Submitted ──pick up / assign──▶ UnderReview ◀──provide info── InfoRequested
                                  │  │  └──────request info──────▶  │
                          approve │  └──reject──▶ Rejected ◀──reject─┘
                                  ▼               (final)
                               Approved ──mark paid──▶ Settled (final)
```

| From | To | Action | Who | Rules |
|---|---|---|---|---|
| (none) | Submitted | Submit | Claimant | Validated; reserve = amount claimed; idempotency key required |
| Submitted | UnderReview | Pick up | Officer in the claim's market | Sets the assigned officer |
| Submitted | UnderReview | Assign | Manager | Sets the assigned officer |
| UnderReview | InfoRequested | Request info | Assigned officer | Message required |
| InfoRequested | UnderReview | Provide info | Owning claimant | Reply required |
| UnderReview | Approved | Approve | Assigned officer | Approved amount ≤ amount claimed; reserve = approved amount |
| UnderReview, InfoRequested | Rejected | Reject | Assigned officer | Reason code + note; reserve = 0; final |
| Approved | Settled | Mark paid | Assigned officer | Reserve = 0; final |
| UnderReview, InfoRequested | (unchanged) | Reassign | Manager | Logged in history |
| UnderReview, InfoRequested | (unchanged) | Update reserve | Assigned officer | Logged in history and as a ReserveChange |

- **Open claims** (counted in exposure) are Submitted, UnderReview, InfoRequested and Approved. An approved claim that hasn't been paid is still a liability.
- Transitions are methods on the Claim entity, checked against a transition table. An invalid transition or role returns **409** (or **403**) with a problem-details body.
- The rules are unit-tested without a database.

## REST and Kafka

**REST** carries every command and query a user waits for:
- Submitting and reading claims.
- The officer queue.
- Pick up, assign and reassign.
- Requesting and providing info.
- Reserve updates.
- Approve, reject and settle.
- Dashboard reads.

The Angular app polls dashboards every 10–15 seconds.

**Kafka** carries domain events on topic `claims.events`, keyed by claim id so events for one claim stay in order:

| Event | Raised when |
|---|---|
| ClaimSubmitted | A claimant submits a claim |
| ClaimAssigned | An officer picks up a claim, or a manager assigns or reassigns it |
| InfoRequested | An officer asks the claimant for more information |
| InfoProvided | The claimant replies |
| ReserveChanged | An officer changes the reserve |
| ClaimApproved | An officer approves a claim |
| ClaimRejected | An officer rejects a claim |
| ClaimSettled | An approved claim is marked paid |

- **Message:** key = claim id; header `eventType`; value = the JSON payload below.
- **Payload:** every event has the same shape, an envelope plus a snapshot of the claim after the change, with the values from before the change next to it. A consumer can update its projections from one event without calling back into Claims. No free text (descriptions, notes, messages) is ever put on the topic.

| Field | Type | Notes |
|---|---|---|
| `eventId` | uuid | Unique per event; consumers use it to skip duplicates |
| `eventType` | string | One of the event names above |
| `version` | int | Payload schema version, currently `1` |
| `occurredAt` | timestamp (UTC) | When the change happened |
| `claimId` | uuid | Also the message key |
| `claim.reference` | string | e.g. `CLM-000042` |
| `claim.marketCode`, `claim.line`, `claim.currency` | string | |
| `claim.status`, `claim.previousStatus` | string | `previousStatus` is null on ClaimSubmitted; equal to `status` when the status didn't change |
| `claim.assignedOfficerId`, `claim.previousOfficerId` | uuid? | |
| `claim.currentReserve`, `claim.previousReserve` | decimal | `previousReserve` is 0 on ClaimSubmitted |
| `claim.amountClaimed`, `claim.approvedAmount` | decimal, decimal? | |
| `claim.submittedAt`, `claim.decidedAt` | timestamp, timestamp? | |
- **Consumers:** the Insights module, in the same process. Other consumers, such as notifications, payments or a data warehouse, would subscribe to the same topic. They are not built here.

**Reliable publishing (transactional outbox):**
1. The command handler changes the claim and inserts an `OutboxMessage` in one database transaction.
2. A background publisher reads unpublished rows in order, publishes them with the claim id as key, and sets `PublishedAt`.
3. The publisher stops a batch at the first failure, so a later event for a claim is never sent before an earlier one.
   - **Transient failures** (broker down, timeouts, topic not yet available) are logged and retried on the next poll **without limit**, so a Kafka outage of any length loses no events.
   - **Permanent failures** (the message itself is rejected) count toward `Attempts`. After 5 a row is logged and skipped. There's no dead-letter topic.
   - *Changed in slice 4:* the first design counted every failure, which would have dropped events after a short outage.
4. The publisher creates the topic (3 partitions) on first use, so the API starts and accepts claims even when Kafka is down.
5. **Single instance only.** The publisher assumes one API instance. Running several would need row claiming (`SELECT … FOR UPDATE SKIP LOCKED`) to avoid duplicate publishes; at-least-once consumers would still cope, but ordering per claim would not be guaranteed.
6. The Insights consumer records each `eventId` in `ProcessedEvent` in the same transaction as its projection update. It skips any event it has already processed.

## Concurrency and duplicates

- **Two officers on one claim:** the Claim row carries an EF Core concurrency token mapped to Postgres `xmin`. The second save fails with a concurrency exception, and the API returns 409 ("claim was changed by someone else"). The state machine check also rejects stale actions, such as picking up a claim that's already UnderReview.
- **Duplicate submission:** the client sends an `Idempotency-Key` (UUID per form). A unique index on (ClaimantId, IdempotencyKey) catches repeats. The claim also stores a hash of the request body: a repeat with the same body returns the original claim, and the same key with a different body returns 409 `idempotency_key_reused`, which catches client bugs. The UI also disables Submit while a request is in flight.
- **Duplicate events:** handled by ProcessedEvent (see above).

## Auth and roles

- Seeded users cover every role.
- `POST /api/auth/dev-login { userId }` returns a signed JWT with `sub`, `role` and `marketId`. There are no passwords. This is for local use only.
- Endpoints use the standard ASP.NET Core `[Authorize]` attribute with role policies. Rules about which data a user may touch live in the application layer and are tested:
  - **Claimant:** only their own claims.
  - **Officer:** the queue and claims in their own market; can act only on claims assigned to them.
  - **Manager:** dashboards across all six markets; can assign and reassign claims in UnderReview or InfoRequested.

## API contract

All endpoints are under `/api` and use JSON. Every endpoint except `health`, `dev-users` and `dev-login` needs a bearer token.

### Conventions

- **Errors** use problem details (RFC 9457): `{ type, title, status, detail, traceId }`. A 400 adds `errors: { field: [messages] }`. A 409 adds `code`: `invalid_transition`, `concurrency_conflict` or `idempotency_key_reused`.
- **401** (no or invalid token) can come from any authenticated endpoint, so the tables below don't repeat it.
- **Routes:** `{id}` routes carry a UUID constraint, so `mine`, `queue` and `assigned` are never read as ids.
- **Development only:** `dev-users` and `dev-login` exist only in the Development environment. Anywhere else they return 404.
- **403 vs 404:** a caller with the wrong role gets **403**. A claim the caller isn't allowed to see returns **404**, as if it didn't exist, so claim ids can't be probed. A staff member who can see a claim but isn't allowed to act on it (for example, an officer who isn't the assigned one) gets **403**.
- **409** means one of three things:
  - `invalid_transition`: the action isn't allowed from the claim's current status.
  - `concurrency_conflict`: someone else changed the claim between read and write (`xmin`).
  - `idempotency_key_reused`: a claim was already submitted with this key and a different body.
- **Formats:**
  - Enums are strings (`"Motor"`, `"UnderReview"`).
  - Money is a decimal number with 2 places, plus the claim's `currency`.
  - Timestamps are ISO 8601 UTC. `incidentDate` is a date.
- **Action responses:** every action endpoint (pick up, approve and so on) returns **200** with the updated claim, in the shape the caller's role sees.

### Shapes

| Shape | Fields |
|---|---|
| `UserSummary` | `id, displayName, role, marketCode?` |
| `ReferenceData` | `markets[{code, name, currency}], lines[], incidentTypes{Motor[], Property[]}, rejectionReasons[{code, label}]` |
| `SubmitClaimRequest` | `marketCode, line, incidentType, incidentDate, description, location, amountClaimed, policyNumber, vehicleRegistration?, propertyAddress?` |
| `ClaimSummary` | `id, reference, status, line, incidentType, marketCode, amountClaimed, currency, submittedAt` (+ `assignedOfficer: UserSummary?` for staff) |
| `ClaimantClaimView` | `ClaimSummary` fields + `incidentDate, description, location, policyNumber, vehicleRegistration?, propertyAddress?, approvedAmount?, rejection{reasonCode, label}?, decidedAt?, settledAt?, history[HistoryEntry]` |
| `StaffClaimView` | `ClaimantClaimView` fields + `claimant: UserSummary, currentReserve, rejection.note?, reserveChanges[{oldAmount, newAmount, reason, actor{displayName, role}, occurredAt}]` |
| `HistoryEntry` | `fromStatus?, toStatus, action, actor{displayName, role}, note?, occurredAt`. `action` is one of `submitted, picked_up, assigned, reassigned, info_requested, info_provided, reserve_changed, approved, rejected, settled`. `fromStatus` is null for `submitted`. For `reassigned` and `reserve_changed`, `fromStatus` and `toStatus` are both the current status |
| `Page<T>` | `items[T], page, pageSize, total` |

Claimants don't see reserves, reserve changes, internal rejection notes or reassignments. Their `history` shows status changes, info requests, their replies and decisions, and leaves out `reassigned` and `reserve_changed` entries.

**Validation for `SubmitClaimRequest`:**
- `marketCode` must be a known market.
- `incidentType` must belong to `line`.
- `incidentDate` must not be in the future.
- `description` and `location` are required (description up to 2000 characters, location up to 200).
- `amountClaimed` must be > 0, with at most 2 decimal places and 16 digits before the point.
- `policyNumber` must not be empty (C4), up to 50 characters.
- `vehicleRegistration` is required for Motor; `propertyAddress` is required for Property (C3). Whatever the line, `vehicleRegistration` is at most 20 characters and `propertyAddress` at most 200.

### Public and shared

| Method | Path | Who | Request | Success | Errors |
|---|---|---|---|---|---|
| GET | `/api/health` | Anyone | — | 200 `{status: "ok"}` | 503 `{status: "unavailable"}` (database unreachable) |
| GET | `/api/auth/dev-users` | Anyone (Development only) | — | 200 `UserSummary[]` | 404 (outside Development) |
| POST | `/api/auth/dev-login` | Anyone (Development only) | `{userId}` | 200 `{token, user: UserSummary}` | 400, 404 (unknown user; outside Development) |
| GET | `/api/reference-data` | Any role | — | 200 `ReferenceData` | — |
| GET | `/api/claims/{id}` | Claimant (own), officer (own market), manager (any) | — | 200 `ClaimantClaimView` or `StaffClaimView` | 404 |

### Claimant

| Method | Path | Who | Request | Success | Errors |
|---|---|---|---|---|---|
| POST | `/api/claims` | Claimant | Header `Idempotency-Key` (UUID) + `SubmitClaimRequest` | 201 `ClaimantClaimView` + `Location`; 200 with the original claim on a repeat key with the same body | 400 (validation, missing key), 403, 409 (`idempotency_key_reused`) |
| GET | `/api/claims/mine` | Claimant | — | 200 `ClaimSummary[]`, newest first | 403 |
| POST | `/api/claims/{id}/info-responses` | Claimant who owns the claim | `{message}` (required, up to 2000 characters) | 200 `ClaimantClaimView` (status → UnderReview) | 400, 403, 404, 409 (not InfoRequested; conflict) |

### Officer

| Method | Path | Who | Request | Success | Errors |
|---|---|---|---|---|---|
| GET | `/api/claims/queue` | Officer | — | 200 `ClaimSummary[]`: Submitted, unassigned, own market, oldest first | 403 |
| GET | `/api/claims/assigned` | Officer | — | 200 `ClaimSummary[]`: open claims assigned to the caller | 403 |
| POST | `/api/claims/{id}/pick-up` | Officer in the claim's market | — | 200 `StaffClaimView` (status → UnderReview, assigned to caller) | 403, 404, 409 (not Submitted / already taken; conflict) |
| POST | `/api/claims/{id}/info-requests` | Assigned officer | `{message}` (required, up to 2000 characters) | 200 `StaffClaimView` (status → InfoRequested) | 400, 403, 404, 409 (not UnderReview; conflict) |
| POST | `/api/claims/{id}/reserve` | Assigned officer | `{amount, reason}` (amount ≥ 0, at most 9,999,999,999,999,999.99 so it fits the column; reason required) | 200 `StaffClaimView` | 400, 403, 404, 409 (not UnderReview or InfoRequested; conflict) |
| POST | `/api/claims/{id}/approve` | Assigned officer | `{approvedAmount, note?}` (> 0 and ≤ amountClaimed; `note` is stored as the history entry's note) | 200 `StaffClaimView` (status → Approved, reserve = approvedAmount) | 400, 403, 404, 409 (not UnderReview; conflict) |
| POST | `/api/claims/{id}/reject` | Assigned officer | `{reasonCode, note}` (known reason; note required) | 200 `StaffClaimView` (status → Rejected, reserve = 0) | 400, 403, 404, 409 (not UnderReview or InfoRequested; conflict) |
| POST | `/api/claims/{id}/settle` | Assigned officer | — | 200 `StaffClaimView` (status → Settled, reserve = 0) | 403, 404, 409 (not Approved; conflict) |

### Manager (and officer insights)

| Method | Path | Who | Request | Success | Errors |
|---|---|---|---|---|---|
| GET | `/api/claims` | Manager | Query: `market?, status?, line?, assignedOfficerId?, page=1, pageSize=20 (max 100)` | 200 `Page<ClaimSummary>`, newest first | 400 (bad filter), 403 |
| GET | `/api/officers` | Manager | Query: `market?` | 200 `UserSummary[]` | 400, 403 |
| POST | `/api/claims/{id}/assign` | Manager | `{officerId}` (an officer in the claim's market) | 200 `StaffClaimView`. Submitted → UnderReview; in UnderReview or InfoRequested the officer changes and the status stays the same | 400 (unknown officer or wrong market), 403, 404, 409 (Approved, Rejected or Settled; conflict) |
| GET | `/api/insights/workload` | Manager (any market); officer (own market only) | Query: `market?` | 200 `[{marketCode, unassignedCount, officers[{officer: UserSummary, openByStatus{status: count}}]}]` | 400, 403 |
| GET | `/api/insights/performance` | Manager (any market); officer (own market only) | Query: `market?, from?, to?` (default: last 30 days) | 200 `[{officer: UserSummary, marketCode, closedCount, approvedCount, rejectedCount, avgDaysToDecision}]` | 400 (from after to), 403 |
| GET | `/api/insights/exposure` | Manager | Query: `market?, line?` | 200 `{items[{marketCode, currency, line, status, claimCount, reserveTotal}], totalsByCurrency[{currency, reserveTotal}]}` | 400, 403 |

Officers see workload and performance for their own market only, because the brief says claims staff see team workload and performance (R5). For an officer, `market` defaults to their own, and asking for another market returns 403. Exposure is manager-only. Performance is summed from `OfficerDailyPerformance` rows between `from` and `to`, which are inclusive dates in UTC. `avgDaysToDecision` is `null` when the officer has no decisions in the period.

Insights data comes from the Kafka-fed projections, so it can lag a few seconds behind the claim endpoints (under a second when measured locally). There's no FX conversion, so totals are grouped by currency (M2). Workload and performance list every officer in the market, including those with nothing open.

**How the projections are updated.** Each event carries the claim's state before and after the change (see the payload table), so the consumer never reads the claims tables:
- **Workload and exposure:** take the claim out of its previous (officer, status) bucket and the previous reserve out of its previous (market, line, status) bucket, then add it to the current ones. Only open statuses are counted, so a rejected or settled claim simply drops out. A reserve change keeps the status, so only the total moves.
- **Performance:** ClaimApproved and ClaimRejected add a decision (and the submitted-to-decided time) to the officer's row for the event's UTC date; ClaimRejected and ClaimSettled add a closed claim.
- **Atomic updates:** each change is a SQL upsert that adds a delta (`… ON CONFLICT DO UPDATE SET n = n + delta`), never read-then-write, and rows are touched in a fixed order. Events applied at the same time (several consumer instances, or a redelivery overlapping the original) can't overwrite each other's counts. *Changed after a review:* the first version read and rewrote rows through EF Core, which lost updates under concurrency.
- **Idempotency and offsets:** the event id is inserted into `ProcessedEvent` first, in the same transaction (`ON CONFLICT DO NOTHING`); if it's already there, nothing else runs. The Kafka offset is committed only after the transaction. If the database is down, the consumer goes back to the same message and retries. An unreadable message or an unknown payload version is logged and skipped.
- **Restart after a hard kill:** a consumer that was killed without closing stays in the consumer group until its session times out (about 45 seconds), so the dashboards pause for that long. A normal shutdown closes the consumer and the pause doesn't happen.

## Libraries

| Concern | Choice | Not chosen |
|---|---|---|
| Runtime | .NET 10 (LTS) | .NET 11 (STS) |
| API style | Minimal APIs, grouped per module | Controllers |
| ORM | EF Core + Npgsql | Dapper |
| Migrations | EF Core migrations, applied at startup in Development | DbUp / SQL scripts |
| Validation | FluentValidation | DataAnnotations |
| API docs | Microsoft.AspNetCore.OpenApi + Scalar UI | Swashbuckle |
| API contract | Endpoints, shapes and error codes agreed in the API contract section of this doc before coding; the generated OpenAPI is published | Hand-written `openapi.yaml` first |
| Logging | Built-in `ILogger`, JSON console output. A correlation id was planned but not built; error responses carry ASP.NET Core's `traceId` | Serilog |
| Unit tests | xUnit + Shouldly | NUnit, FluentAssertions (v8 is commercially licensed) |
| Integration tests | WebApplicationFactory + Testcontainers (PostgreSQL, Kafka) | EF InMemory / SQLite (can't test `xmin`, partial indexes or transactions) |
| Kafka client | Confluent.Kafka | MassTransit |
| Avoided | MediatR, AutoMapper | Commercial licences; not needed at this size |
| Frontend | Angular 21 (standalone components, signals), plain CSS, Vitest | Angular 22 (needs Node 24.15+, newer than the development machine had); Angular Material (theme setup and a dependency to explain, for little gain on a few screens) |
| Frontend to API | Angular dev server proxies `/api` to the API, so the browser sees one origin | CORS in the API (a backend change, and only needed once the app is deployed separately) |

## Local development

- `docker compose up -d` starts PostgreSQL 17 and Kafka (`apache/kafka`, KRaft mode, single broker, no ZooKeeper).
- The API runs with `dotnet run`. In Development it applies migrations and seeds markets and users. The outbox publisher creates the Kafka topic on first use.
- The Angular app runs with `npm start` in `web/` on http://localhost:4200. Its dev server proxies `/api` to the API on port 5009, so there's no CORS setup.
- Exact commands live in the README.

## Deliberately not building

These are left out on purpose to fit the 5-hour cap. Each is a known gap, not an oversight.

**Product scope**
- Payment processing and bank integration.
- File storage, virus scanning and previews (attachments are metadata at most).
- Email, SMS and push notifications.
- Policy administration and coverage checks.
- Fraud detection and automatic triage.
- Actuarial reserving (IBNR), reinsurance, deductibles and excess logic.
- Live FX rates.
- Rules that vary by market (regulatory deadlines, language or localisation).
- Data retention, GDPR erasure and regulatory reporting.
- Historical analytics, a BI warehouse and trend dashboards.
- A list of an officer's closed claims. The cheap way to add it later is a `status=closed` filter on `/api/claims/assigned`.

**Architecture and infrastructure**
- A second service or API gateway.
- Real authentication and authorisation (SSO, OAuth or an identity provider), password flows and refresh tokens.
- SignalR or WebSocket push (polling is used instead).
- ETag/If-Match for stale screens.
- A schema registry (versioned JSON is used instead).
- A dead-letter topic, and retries beyond the basics.
- Rebuilding or reconciling the Insights projections. If they drift from the claims data (for example after a skipped event), the fix is to clear the insights tables and replay `claims.events` from the start with a new consumer group. There's no tool or check for this.
- Scaling and resilience (high availability).
- Containerising the API.
- Deployment, CI/CD and cloud infrastructure (local only).

**Frontend**
- Anything beyond the screens built: sign-in, the claimant's list, submit form and claim page; the officer's queue, assigned list, claim actions and market dashboard; the manager's dashboard, claim search and assignment.
- Frontend end-to-end tests (a headless-browser smoke run was done by hand), accessibility review, and a production build served by the API.

## Build plan

| Slice | Scope | Time | Status |
|---|---|---|---|
| 0 | Solution skeleton, Compose, health endpoint, Testcontainers test harness | 30m | Done |
| 1 | Dev-login auth, seed data, claimant submits and reads a claim (idempotency) | 45m | Done |
| 2 | Officer queue, pick up, state machine, optimistic concurrency | 45m | Done |
| 3 | Request/provide info, reserve changes, approve/reject/settle, reassign | 45m | Done (also manager search and officer list) |
| 4 | Outbox and Kafka publisher | 35m | Done |
| 5 | Insights consumer and dashboards (workload, performance, exposure) | 40m | Done; SQL fallback not needed |
| 6 | README, docs, final branding and path scan | 20m | Done |
| 7 | Angular, if time permits | remainder | Done: claimant, officer and manager screens |

The backend totals about 4h20m. **Checkpoint at the 3-hour mark:** if slice 4 isn't done, use the SQL fallback for dashboards.
