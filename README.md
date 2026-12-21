# Secure Proxy API

Backend-only proxy. Callers request a configured operation key. The proxy loads destination, method, and path from SQL Server and forwards only after every policy check passes.

See `DESIGN-NOTES.md` for request flow and design choices.

## Stack

- .NET 8
- ASP.NET Core Web API
- Entity Framework Core
- SQL Server
- SQLite in memory for automated tests

## Build and test

```bash
dotnet test
```

Rejected-path tests assert that the mock destination received no HTTP request.

## Run locally

```bash
docker compose up -d
dotnet ef database update --project src/SecureProxy.Api
dotnet run --project src/SecureProxy.Api --launch-profile http
```

Listens on `http://localhost:5091`. Seed at least one destination and operation before expecting HTTP 200.

```bash
curl -X POST http://localhost:5091/api/proxy/execute \
  -H "Content-Type: application/json" \
  -d '{"clientId":"customer.get","json":{"urlId":"123"}}'
```

`appsettings.json` contains a local connection string and a local encryption key for development only.

## Documents

- `DESIGN-NOTES.md` — architecture
- `DEFECT-REPORT.md` — issues found during implementation
- `AI-USAGE.md` — AI assistance disclosure
