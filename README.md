# claims-platform

A claims platform for motor and property claims across six markets. Claimants report and track claims; claims staff assess and settle them; managers see workload, performance and liability exposure.

- Design: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)
- Assumptions: [docs/ASSUMPTIONS.md](docs/ASSUMPTIONS.md)

Runs locally only.

## Prerequisites

- .NET 10 SDK
- Docker with Docker Compose

## Run

```sh
# 1. Start PostgreSQL and Kafka
docker compose up -d

# 2. Start the API (http://localhost:5009)
dotnet run --project src/ClaimsPlatform.Api
```

- Health check: http://localhost:5009/api/health
- API reference (Scalar): http://localhost:5009/scalar

## Try it

In Development the API applies migrations and seeds six generic markets and dev users on startup. There are no passwords: pick a user and get a token.

```sh
# List the seeded users (claimants, officers, a manager)
curl http://localhost:5009/api/auth/dev-users

# Get a token for Claimant One
curl -X POST http://localhost:5009/api/auth/dev-login   -H "Content-Type: application/json"   -d '{"userId":"20000000-0000-0000-0000-000000000001"}'

# Submit a claim (send a new UUID as Idempotency-Key for each new claim)
curl -X POST http://localhost:5009/api/claims   -H "Authorization: Bearer <token>"   -H "Content-Type: application/json"   -H "Idempotency-Key: 6f1c2a9e-8f3b-4c1d-9b6e-1a2b3c4d5e6f"   -d '{"marketCode":"MKT-B","line":"Property","incidentType":"Water","incidentDate":"2026-11-20",
       "description":"Burst pipe in the kitchen.","location":"Kitchen","amountClaimed":3400.00,
       "policyNumber":"POL-2002","propertyAddress":"12 River Lane"}'
```

Dev login exists only where `DevAuth:Enabled` is true (Development). The signing key in `appsettings.Development.json` is a local-only value, not a secret.

## Test

```sh
dotnet test
```

Unit tests need nothing. Integration tests start their own PostgreSQL container with Testcontainers, so Docker must be running; they don't need `docker compose up`.

## Local ports and credentials

| Service | Host port | Notes |
|---|---|---|
| API | 5009 | |
| PostgreSQL | 5433 | Not 5432, to avoid clashing with a local Postgres. User, password and database are all `claims` (local development only). |
| Kafka | 9092 | Single broker, KRaft mode |

Stop everything with `docker compose down`. Add `-v` to also delete the database volume.
