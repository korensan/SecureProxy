# Defect report

The solution was built from an empty .NET 8 project, not from a pre-broken codebase.

Issues addressed during implementation:

1. **Caller-supplied destination URL.** Extra JSON fields are rejected unless `AllowUnknownParameters` is true. The test that sends `destinationUrl` asserts the mock destination received nothing.

2. **Path traversal in path parameters.** `DestinationUrlBuilder` rejects `..`, `\`, and host/scheme changes. The path-traversal test asserts the mock destination received nothing.

3. **HttpClient lifetime.** Outbound calls use `IHttpClientFactory` (`destinations`), not `new HttpClient()` per request.

4. **Invalid AES-GCM tags.** Decrypt failure returns 400 and is not forwarded. Tests cover a flipped tag and malformed Base64.

5. **Stale configuration updates.** `Operation.RowVersion` is a concurrency token. A stale `PUT /api/operations/{id}` returns 409.

6. **Audit update after a successful forward.** If the post-forward log update fails, the caller still receives the destination response. The failure is written to application logs.

No failing tests at submission (`dotnet test`, 19 passed).
