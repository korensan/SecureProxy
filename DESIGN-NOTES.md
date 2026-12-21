# How the proxy works

A caller sends one request:

`POST /api/proxy/execute`

```json
{
  "clientId": "customer.get",
  "json": { "urlId": "123" }
}
```

`clientId` is the name of an allowed action. The caller does not send a URL.

What happens next, in order:

1. `ProxyController` receives the request and gives it to `ProxyService`.
2. `ProxyService` loads that action from SQL Server, every time. No cache.
3. If the action is missing, disabled, or its destination is disabled, stop. Do not call the other server.
4. If the action requires encryption, decrypt AES-GCM first. A bad tag stops here.
5. Check `json`: it must be an object, it must have `urlId`, and extra fields must match `ParameterRule`.
6. Build the destination URL from the database only (`BaseUrl` + `Path`). Reject `..` and host changes.
7. Copy only allow-listed headers. Never copy `Authorization` or `Cookie`.
8. Write an audit row. If that write fails, stop. Do not call the other server.
9. Call the destination with `IHttpClientFactory`. No retry.
10. Return the destination status and body. Then try to update the audit row. If that update fails, still return the destination answer.

Fail closed: a request reaches the destination only after every check passed.

# Files to open in a review

- `ProxyController.cs` — the door. Gets the request, returns the answer.
- `ProxyService.cs` — the checks and the call to the destination.
- `DestinationUrlBuilder.cs` — builds the URL from config, not from the caller.
- `ProxyDbContext.cs` — tables: destinations, operations, parameter rules, headers, logs.
- `tests/SecureProxy.Api.Tests` — mock destination that records every call.
- `DESIGN-NOTES.md` — this file. Why we chose these rules.

# Decisions

## Config

Read from the database on every request. Disable must apply on the next request. A memory copy could still allow a disabled action for a short time. If load becomes a problem, a short cache can be added later.

## Audit log

Before the destination call, the log write is required. After the destination answers, the log update is best-effort. Work already done cannot be undone. Rejected requests are also logged. If a rejection log fails, still return the rejection.

## Retry

The proxy does not retry. A second send could run a POST twice. A GET retry can be added later if needed.

## HTTP connections

Use `IHttpClientFactory`. Do not create a new `HttpClient` per request.

## Parameters

Unknown JSON fields are rejected unless `AllowUnknownParameters` is true. Default is false.

## Errors

Proxy errors return `{ "error": "..." }` and a proxy status code (404, 403, 400, 413, 502, 504, 503). Destination answers keep the destination status code. No hostnames, secrets, or stack traces in client errors.

## Headers

Only names in `HeaderRule` are copied. `Authorization`, `Cookie`, and hop-by-hop headers are never copied.

## Encryption

Keys live in configuration (`EncryptionKeys`), not in SQL. The payload is `nonce + ciphertext + tag` in Base64. A bad tag returns 400 and is not forwarded.

## Concurrency

`PUT /api/operations/{id}` sends `RowVersion`. A stale version returns 409.

## Tests

Tests use SQLite in memory and a fake HTTP handler. Production uses SQL Server. Rejected cases assert the fake destination got zero requests.

## Database on this Mac

Code targets SQL Server. There is no local SQL Server yet (Docker was not installed). Apply the migration when SQL is available:

`dotnet ef database update --project src/SecureProxy.Api`
