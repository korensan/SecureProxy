# Design notes

## Request flow

Callers send:

`POST /api/proxy/execute`

```json
{
  "clientId": "customer.get",
  "json": { "urlId": "123" }
}
```

`clientId` is a configured operation key. The caller does not choose a URL, HTTP method, or path.

Order of work in `ProxyService`:

1. Load the operation and destination from SQL Server on every request. No cache.
2. Reject unknown, disabled, or destination-disabled operations. Do not forward.
3. Decrypt AES-GCM when the operation requires it. A bad tag is rejected and not forwarded.
4. Validate JSON: object body, required `urlId`, parameter rules. Unknown fields are rejected unless allowed.
5. Build the destination URL from `BaseUrl` + `Path` only. Reject `..` and host changes.
6. Copy allow-listed headers only. Never copy `Authorization`, `Cookie`, or hop-by-hop headers.
7. Write an audit row. If that write fails, do not forward.
8. Call the destination once with `IHttpClientFactory`. No retry.
9. Return the destination status and body. If the audit update then fails, still return that response.

Fail closed: the destination is contacted only after every check has passed.

## Layout

| File | Role |
|------|------|
| `ProxyController.cs` | HTTP entry point |
| `ProxyService.cs` | Policy checks and forwarding |
| `DestinationUrlBuilder.cs` | Trusted URL construction |
| `ProxyDbContext.cs` | EF Core model |
| `tests/SecureProxy.Api.Tests` | Tests with a recording mock destination |

## Decisions

**Configuration.** Read from the database per request so a disable takes effect on the next call. A memory cache would leave a short window where a disabled operation still forwards. A short TTL cache can be added later if load requires it.

**Audit.** The insert before forward is required. The update after the destination responds is best-effort, because the call cannot be undone. Rejections are logged too; a failed rejection log still returns the rejection.

**Retry.** The proxy does not retry. A lost response after a successful POST could otherwise run twice. Callers may retry safe GETs themselves.

**HTTP client.** `IHttpClientFactory` named client `destinations`. Per-request `HttpClient` creation is avoided.

**Parameters.** Unknown JSON fields are rejected unless `AllowUnknownParameters` is true (default false).

**Errors.** Proxy failures return `{ "error": "..." }` with a proxy status (400, 403, 404, 413, 499, 502, 503, 504). Destination responses keep the destination status. Client errors do not include hostnames, secrets, or stack traces.

**Encryption.** Key material is not stored in SQL. `EncryptionProfile.KeyName` maps to `EncryptionKeys:{name}` in configuration. Payload format is Base64(`nonce || ciphertext || tag`).

**Concurrency.** `PUT /api/operations/{id}` requires `RowVersion`. A stale token returns 409 Conflict.

**Tests.** xUnit + `WebApplicationFactory`. SQLite in memory for data. A recording `HttpMessageHandler` for the destination. Rejected cases assert the handler received zero requests. Production remains SQL Server.

**Local SQL Server.** `docker-compose.yml` runs SQL Server. Apply migrations with `dotnet ef database update --project src/SecureProxy.Api`. Tests do not need that instance.

**Not in this version.** Full configuration-history table; rate limiting and circuit breaking (retries are intentionally not added for non-idempotent calls).
