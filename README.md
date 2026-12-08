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

## Test

```sh
dotnet test
```

Integration tests start their own PostgreSQL container with Testcontainers, so Docker must be running. They don't need `docker compose up`.

## Local ports and credentials

| Service | Host port | Notes |
|---|---|---|
| API | 5009 | |
| PostgreSQL | 5433 | Not 5432, to avoid clashing with a local Postgres. User, password and database are all `claims` (local development only). |
| Kafka | 9092 | Single broker, KRaft mode |

Stop everything with `docker compose down`. Add `-v` to also delete the database volume.
