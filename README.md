# Secure Proxy API

Backend-only proxy. Callers send an operation key. The proxy loads the destination from configuration and forwards only if every check passes.

Read `DESIGN-NOTES.md` first. It is the short story of a request, the files to open in a review, and the decisions.

## Stack

- .NET 8
- ASP.NET Core Web API
- Entity Framework Core
- SQL Server (production)
- SQLite in memory (tests only)

## Build and test

```bash
dotnet test
```

19 tests. The mock destination records every HTTP call. Rejected cases check that it received nothing.

## Run the API

Needs SQL Server. On a Mac:

```bash
docker compose up -d
dotnet ef database update --project src/SecureProxy.Api
dotnet run --project src/SecureProxy.Api --launch-profile http
```

The API listens on `http://localhost:5091`.

```bash
curl -X POST http://localhost:5091/api/proxy/execute \
  -H "Content-Type: application/json" \
  -d '{"clientId":"customer.get","json":{"urlId":"123"}}'
```

You also need a destination row and an operation row in SQL before this returns 200.

Local connection string is in `src/SecureProxy.Api/appsettings.json`. The password and `EncryptionKeys:local` are for local development only.

## Other docs

- `DESIGN-NOTES.md` — architecture
- `DEFECT-REPORT.md` — issues found while building
- `AI-USAGE.md` — AI tools used
