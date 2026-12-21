# Defect report

This project was built from a blank solution, not from a broken starter codebase. There was no existing proxy to debug.

Problems we caught while building, and how they were fixed:

1. **Caller could try to send a destination URL in JSON.** Extra fields are rejected unless the operation sets `AllowUnknownParameters`. Tests prove `destinationUrl` never reaches the mock destination.

2. **Path values like `../secret` could change the destination path.** `DestinationUrlBuilder` rejects `..`, `\`, and host changes. The path-traversal test asserts the mock got zero requests.

3. **A new `HttpClient` per request would leak sockets.** The app uses `IHttpClientFactory` and a named client `destinations`.

4. **Invalid AES-GCM tags must not be forwarded.** Decrypt failures return 400 and the mock destination stays empty.

5. **Two people updating the same operation.** `RowVersion` is a concurrency token. A stale `PUT /api/operations/{id}` returns 409.

6. **Audit after a destination answer can fail.** The caller still receives the destination response. The failure is written to the application log.

No open defects known in the current tests (19 passed).
