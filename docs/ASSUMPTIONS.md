# Assumptions

The problem statement (docs/PROBLEM.md) is deliberately underspecified. These are the assumptions the build rests on. Each is marked **Confirmed** (kept as proposed), **Changed** (revised from the first proposal) or **Added** (added after the first list).

## Claim types

| # | Assumption | Status |
|---|---|---|
| C1 | Two lines only: motor and property. Each claim belongs to exactly one. | Confirmed |
| C2 | A small fixed list of incident types per line (motor: collision, theft, glass, third-party; property: fire, water, storm, theft), not configurable. | Confirmed |
| C3 | Common fields (incident date, description, location, amount claimed) plus one line-specific field: vehicle registration for motor, property address for property. | Changed |
| C4 | No policy table. The policy number is stored as a plain string with a non-empty check. | Changed |

## Markets

| # | Assumption | Status |
|---|---|---|
| M1 | The six markets are seeded reference data (code, name, currency, timezone) with generic names. | Confirmed |
| M2 | Each market uses its own currency. Exposure is reported per currency, with no live FX. | Confirmed |
| M3 | Every claim belongs to one market. Each officer belongs to exactly one market. | Changed |
| M4 | The workflow and rules are the same in every market (no regulatory variation). | Confirmed |
| M5 | Claimants have no market. The claimant chooses the market when submitting a claim. | Added |

## Roles

| # | Assumption | Status |
|---|---|---|
| R1 | Claimants see only their own claims. | Confirmed |
| R2 | Claims officers take claims from their market's queue and can only act on claims assigned to them. | Confirmed |
| R3 | A manager is a staff role with dashboards across all six markets and can reassign claims that are under review or waiting for info. It's not a separate app. | Confirmed |
| R4 | Login is a stub (seeded users with simple tokens, or a role header), not a real identity provider. | Confirmed |
| R5 | Officers see workload and performance for their own market, because the brief says claims staff see team workload and performance. Exposure stays manager-only. | Added |

## Lifecycle

| # | Assumption | Status |
|---|---|---|
| L1 | Statuses: Submitted → Under review → (Info requested ⇄ Under review) → Approved → Settled, or → Rejected from Under review or Info requested. Rejected and Settled are final. | Changed |
| L2 | Officers take claims themselves (pull). Managers can reassign. | Confirmed |
| L3 | An info request is free text. The claimant replies in text. Attachments are metadata only, or left out. | Confirmed |
| L4 | No notification entity. The claimant sees info requests and decisions on the claim detail page, from the claim's status history. | Changed |
| L5 | Claimants can't withdraw or reopen claims. | Confirmed |

## Performance

| # | Assumption | Status |
|---|---|---|
| P1 | Workload means open claims per officer and per status, plus unassigned queue size, per market. | Confirmed |
| P2 | Performance means claims closed per officer over a period, average time from submission to decision, and the approval/rejection ratio. | Confirmed |
| P3 | Dashboards read from Insights projection tables that Kafka claim events keep up to date, so they can lag a few seconds behind. Calculating from current data on request is the fallback. No historical warehouse or trend charts. | Changed |

## Liability exposure

| # | Assumption | Status |
|---|---|---|
| E1 | Exposure is the sum of reserves (the officer's estimate of what will be paid) on open claims, by market, line and status. | Confirmed |
| E2 | The reserve starts at the amount claimed and the officer changes it during assessment. Changes are recorded. | Confirmed |
| E3 | No actuarial measures (no IBNR, no reinsurance recoveries, no deductibles beyond a single field). | Confirmed |

## Settlement

| # | Assumption | Status |
|---|---|---|
| S1 | Settlement means recording an approved amount (at most the amount claimed) and marking it paid. There's no real payment integration. | Confirmed |
| S2 | One settlement payment per claim. No partial or instalment payments. | Confirmed |
| S3 | Rejection requires a reason from a fixed list, plus free text. | Confirmed |
| S4 | No approval limits: an officer can settle any amount. | Confirmed |

## If time permits

- Manager sign-off above a settlement threshold (see S4).

## Open until the panel answers

If there is no reply, I will build on the assumptions below.

- **R3, manager role:** a manager is a staff role with dashboards and reassignment, not a separate actor.
- **E1, liability exposure:** exposure is the sum of reserves on open claims.
- **Kafka expectation:** it's unclear whether a real event-driven integration is expected or only a sound placement of events. Working assumption: Kafka claim events feed the Insights read model, and are also available to consumers we don't build (see ARCHITECTURE.md).

## Questions for the hiring panel

1. Is a "manager" a separate role, or a staff member with extra views?
2. What do you mean by "liability exposure": reserves on open claims, amounts claimed, or something actuarial?
3. What should "performance" measure: throughput, time to decision, SLA compliance, or quality?
4. Do the six markets differ in rules (statuses, documents, regulatory deadlines) or only in currency and language?
5. Should exposure be totalled across markets in one currency?
6. Is there a policy system to check against, or can claims stand alone?
7. Are approval limits or four-eyes approval expected above a settlement amount?
8. How much weight do you give to a working frontend versus backend depth, tests and design docs?
9. For Kafka, do you expect a real event-driven integration (consumers that matter), or is it enough to show you know where events belong?
10. Are document uploads expected, given they'd add storage and scanning concerns?
11. Do you expect audit history (who changed what, when) as part of the core?

## Out of scope for a 5-hour build

- Real authentication and authorisation (SSO, OAuth or identity provider), password flows
- Payment processing and bank integration
- File storage, virus scanning and previews (metadata at most)
- Email, SMS and push notifications
- Policy administration and coverage checks
- Fraud detection and automatic triage
- Actuarial reserving (IBNR), reinsurance, deductibles and excess logic
- Live FX rates
- Rules that vary by market (regulatory deadlines, language or localisation)
- Data retention, GDPR erasure and regulatory reporting
- Historical analytics, a BI warehouse and trend dashboards
- Scaling and resilience (HA, retries and dead-letter queues beyond the basics, schema registry)
- Deployment, CI/CD and cloud infrastructure (local only)
- A polished frontend: if there's time, the core claimant and officer screens only
