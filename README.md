# claims-platform

A claims platform for motor and property claims across six markets. Claimants report and track claims; claims staff assess and settle them; managers see workload, performance and liability exposure.

- Problem: [docs/PROBLEM.md](docs/PROBLEM.md)
- Design and API contract: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)
- Assumptions and open questions: [docs/ASSUMPTIONS.md](docs/ASSUMPTIONS.md)
- How AI was used: [AI_WORKING_JOURNAL.md](AI_WORKING_JOURNAL.md)

Runs locally only: an ASP.NET Core API, PostgreSQL and Kafka in Docker Compose, and an Angular web app.

## Prerequisites

- .NET 10 SDK
- Docker with Docker Compose
- Node.js 20.19+, 22.12+ or 24+ with npm (for the web app)

## Run

```sh
# 1. Start PostgreSQL and Kafka
docker compose up -d

# 2. Start the API (http://localhost:5009)
dotnet run --project src/ClaimsPlatform.Api

# 3. In a second terminal, start the web app (http://localhost:4200)
cd web
npm install
npm start
```

- Web app: http://localhost:4200. Sign in by picking a seeded user (no passwords).

- Health check: http://localhost:5009/api/health
- API reference (Scalar): http://localhost:5009/scalar

In Development the API applies migrations and seeds six generic markets and dev users on startup. Dev login exists only where `DevAuth:Enabled` is true (Development). The signing key in `appsettings.Development.json` is a local-only value, not a secret.

## How it fits together

```
REST ──▶ API ──▶ Claims module ──▶ PostgreSQL (claim + history + outbox row, one transaction)
                                        │
                     outbox publisher ──┘──▶ Kafka topic claims.events (keyed by claim id)
                                                   │
                     Insights consumer ◀───────────┘──▶ insights tables ──▶ dashboard endpoints
```

One API process holds three modules: Claims (commands, lifecycle, history), Identity (dev users and tokens) and Insights (dashboards). Insights learns about claims only through Kafka events, so dashboards can lag the claim endpoints slightly (under a second locally). Details and reasons are in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Seeded users and markets

There are no passwords: pick a user and get a token from `POST /api/auth/dev-login`.

| User | Id | Role | Market |
|---|---|---|---|
| Claimant One | `20000000-0000-0000-0000-000000000001` | Claimant | any |
| Claimant Two | `20000000-0000-0000-0000-000000000002` | Claimant | any |
| Officer A1 | `20000000-0000-0000-0000-000000000011` | Officer | MKT-A |
| Officer A2 | `20000000-0000-0000-0000-000000000012` | Officer | MKT-A |
| Officer B1 | `20000000-0000-0000-0000-000000000021` | Officer | MKT-B |
| Officer C1 | `20000000-0000-0000-0000-000000000031` | Officer | MKT-C |
| Officer D1 | `20000000-0000-0000-0000-000000000041` | Officer | MKT-D |
| Officer E1 | `20000000-0000-0000-0000-000000000051` | Officer | MKT-E |
| Officer F1 | `20000000-0000-0000-0000-000000000061` | Officer | MKT-F |
| Manager One | `20000000-0000-0000-0000-000000000091` | Manager | all markets |

Markets: MKT-A (USD), MKT-B (EUR), MKT-C (GBP), MKT-D (SGD), MKT-E (AUD), MKT-F (CAD). Each claim is in its market's currency; there is no currency conversion.

## Using the web app

1. Sign in as **Claimant One**, choose **Report a claim**, and submit a claim in MKT-B. You land on the claim's page.
2. Sign out and sign in as **Officer B1** (MKT-B). The claim is in the **Queue**: pick it up, then request information, change the reserve, approve or reject. Only the actions the claim's status allows are shown.
3. As **Claimant One** again, open the claim and reply to the information request.
4. As **Officer B1**, approve and **Mark as paid**. **My market** shows MKT-B's workload and performance.
5. Sign in as **Manager One**: the **Dashboard** shows exposure per currency, workload and performance across all markets (it refreshes every 15 seconds); **All claims** searches every claim, and a claim's page lets the manager assign or reassign it.

## Walkthrough with curl

The same flow against the API directly: one claim from submission to payment, then the manager's dashboards. Run it in a POSIX shell (bash, zsh or Git Bash) with the API running.

```sh
API=http://localhost:5009
token() { curl -s -X POST $API/api/auth/dev-login -H "Content-Type: application/json" \
  -d "{\"userId\":\"$1\"}" | sed 's/.*"token":"\([^"]*\)".*/\1/'; }
CLAIMANT=$(token 20000000-0000-0000-0000-000000000001)
OFFICER=$(token 20000000-0000-0000-0000-000000000021)    # Officer B1, MKT-B
MANAGER=$(token 20000000-0000-0000-0000-000000000091)
# A new random UUID for each new claim (uuidgen where available, otherwise built from /dev/urandom)
KEY=$(uuidgen 2>/dev/null || od -An -N16 -tx1 /dev/urandom | tr -d ' \n' \
  | sed 's/\(.\{8\}\)\(.\{4\}\)\(.\{4\}\)\(.\{4\}\)\(.\{12\}\)/\1-\2-\3-\4-\5/')

# 1. The claimant submits a property claim in MKT-B
ID=$(curl -s -X POST $API/api/claims -H "Authorization: Bearer $CLAIMANT" \
  -H "Content-Type: application/json" -H "Idempotency-Key: $KEY" \
  -d '{"marketCode":"MKT-B","line":"Property","incidentType":"Water","incidentDate":"2026-11-20",
       "description":"Burst pipe in the kitchen.","location":"Kitchen","amountClaimed":3400.00,
       "policyNumber":"POL-2002","propertyAddress":"12 River Lane"}' \
  | sed 's/^{"id":"\([^"]*\)".*/\1/')
echo "claim $ID"

# 2. The MKT-B officer sees it in the queue and picks it up
curl -s $API/api/claims/queue -H "Authorization: Bearer $OFFICER"; echo
curl -s -X POST $API/api/claims/$ID/pick-up -H "Authorization: Bearer $OFFICER"; echo

# 3. The officer asks for more information; the claimant replies
curl -s -X POST $API/api/claims/$ID/info-requests -H "Authorization: Bearer $OFFICER" \
  -H "Content-Type: application/json" -d '{"message":"Please send the plumber'\''s invoice."}'; echo
curl -s -X POST $API/api/claims/$ID/info-responses -H "Authorization: Bearer $CLAIMANT" \
  -H "Content-Type: application/json" -d '{"message":"Invoice attached: 3,100."}'; echo

# 4. The officer adjusts the reserve, approves and marks the claim paid
curl -s -X POST $API/api/claims/$ID/reserve -H "Authorization: Bearer $OFFICER" \
  -H "Content-Type: application/json" -d '{"amount":3100,"reason":"Invoice received"}'; echo
curl -s -X POST $API/api/claims/$ID/approve -H "Authorization: Bearer $OFFICER" \
  -H "Content-Type: application/json" -d '{"approvedAmount":3100,"note":"Covered water damage."}'; echo
curl -s -X POST $API/api/claims/$ID/settle -H "Authorization: Bearer $OFFICER"; echo

# 5. The claimant's view: status and history (internal entries hidden)
curl -s $API/api/claims/$ID -H "Authorization: Bearer $CLAIMANT"; echo

# 6. The manager's dashboards (they're fed by Kafka events, so give them a moment to catch up)
sleep 2
curl -s "$API/api/insights/workload" -H "Authorization: Bearer $MANAGER"; echo
curl -s "$API/api/insights/exposure" -H "Authorization: Bearer $MANAGER"; echo
curl -s "$API/api/insights/performance?market=MKT-B" -H "Authorization: Bearer $MANAGER"; echo
```

Things to try next:
- Send the same submit request again with the same `Idempotency-Key`: you get the same claim back, not a second one.
- Ask an officer from another market (for example Officer A1) to pick up a MKT-B claim: 404, because they can't see it.
- Approve a claim that's still `Submitted`: 409 with `code: "invalid_transition"`.
- Ask for `/api/insights/exposure` as an officer: 403, because exposure is manager-only.

## Test

```sh
dotnet test
```

- Unit tests need nothing.
- Integration tests start their own PostgreSQL and Kafka containers with Testcontainers, so Docker must be running. They don't need `docker compose up`. The first run pulls the images; after that the suite takes about 30 seconds.

Web app unit tests (auth and route guards, which actions each role gets per status, the claim form, error messages):

```sh
cd web
npm test -- --watch=false
```

## Project layout

```
src/ClaimsPlatform.Api/
  Claims/          claim entity, lifecycle rules, claim and action endpoints, events
  Identity/        users, roles, dev login and JWT setup
  Insights/        event consumer, projections, dashboard endpoints
  Outbox/          outbox table and Kafka publisher
  Reference/       markets, claim lines and types, seed data
  Infrastructure/  database context, migrations, error responses
  Health/          health check
tests/
  ClaimsPlatform.Api.UnitTests/         lifecycle rules, validation, events
  ClaimsPlatform.Api.IntegrationTests/  API, database, Kafka and dashboards end to end
web/src/app/
  api/             API client and response types
  auth/            dev sign-in, token interceptor, role guards
  pages/           sign-in, claimant, officer and manager screens
  shared/          claim table, formatting and error messages
docs/              problem statement, assumptions, architecture
```

## Local ports and credentials

| Service | Host port | Notes |
|---|---|---|
| Web app | 4200 | Angular dev server; proxies `/api` to the API |
| API | 5009 | |
| PostgreSQL | 5433 | Not 5432, to avoid clashing with a local Postgres. User, password and database are all `claims` (local development only). |
| Kafka | 9092 | Single broker, KRaft mode |

Stop everything with `docker compose down`. Add `-v` to also delete the database volume. Kafka keeps no data between `down` and `up`; that's fine, because published events are marked in the database and the dashboard tables live there too.

## Troubleshooting

- **A port is already in use.** Something else is on 4200, 5009, 5433 or 9092. Stop it, or change the port in `docker-compose.yml` and `appsettings.Development.json`.
- **Dashboards stop updating for about 45 seconds after a restart.** This happens only if the previous API process was killed rather than stopped (Ctrl+C). Kafka keeps the old consumer in its group until its session times out, then the new one catches up.
- **The web app says it can't reach the API.** Start the API first (`dotnet run --project src/ClaimsPlatform.Api`); the web app's dev server forwards `/api` to port 5009.
- **Dashboards are missing older claims.** Dashboards are built from events. A database that has claims created before the outbox existed (an early local build) won't show those claims. Start clean with `docker compose down -v`.
