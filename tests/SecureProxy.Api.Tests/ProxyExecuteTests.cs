using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecureProxy.Api.Data;
using SecureProxy.Api.Models;

namespace SecureProxy.Api.Tests;

public class ProxyExecuteTests : IClassFixture<ProxyApiFactory>, IAsyncLifetime
{
    private readonly ProxyApiFactory _factory;
    private readonly HttpClient _client;

    public ProxyExecuteTests(ProxyApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public Task InitializeAsync() => _factory.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Valid_operation_is_forwarded()
    {
        var response = await Execute("customer.get", new { urlId = "123" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(_factory.Destination.Requests);
        Assert.Contains("/customers/123", _factory.Destination.Requests[0].Uri, StringComparison.Ordinal);
        Assert.Equal("GET", _factory.Destination.Requests[0].Method);
    }

    [Fact]
    public async Task Unknown_operation_is_rejected()
    {
        var response = await Execute("does.not.exist", new { urlId = "123" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Disabled_operation_is_rejected()
    {
        var response = await Execute("customer.off", new { urlId = "123" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Disabled_destination_is_rejected()
    {
        var response = await Execute("customer.dead-dest", new { urlId = "123" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Caller_cannot_override_destination_url()
    {
        var response = await Execute("customer.get", new
        {
            urlId = "123",
            destinationUrl = "https://evil.example"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Invalid_http_method_is_rejected()
    {
        var response = await Execute("customer.bad-method", new { urlId = "123" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Missing_required_parameter_is_rejected()
    {
        var response = await Execute("customer.get", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Unknown_parameter_is_rejected_by_default()
    {
        var response = await Execute("customer.get", new { urlId = "123", extra = "nope" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Unknown_parameter_is_allowed_when_configured()
    {
        var response = await Execute("customer.open", new { urlId = "123", extra = "ok" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Path_traversal_is_rejected()
    {
        var response = await Execute("customer.get", new { urlId = "../secret" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Disallowed_headers_are_not_forwarded()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/proxy/execute")
        {
            Content = JsonContent.Create(new { clientId = "customer.headers", json = new { urlId = "123" } })
        };
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", "abc");
        request.Headers.TryAddWithoutValidation("Authorization", "secret");
        request.Headers.TryAddWithoutValidation("Cookie", "a=b");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var sent = Assert.Single(_factory.Destination.Requests);
        Assert.True(sent.Headers.ContainsKey("X-Correlation-Id"));
        Assert.False(sent.Headers.ContainsKey("Authorization"));
        Assert.False(sent.Headers.ContainsKey("Cookie"));
    }

    [Fact]
    public async Task Invalid_aes_gcm_tag_is_rejected()
    {
        var encrypted = AesTestHelper.Encrypt("""{"urlId":"123"}""");
        var bytes = Convert.FromBase64String(encrypted);
        bytes[^1] ^= 0xFF;
        var broken = Convert.ToBase64String(bytes);

        var response = await Execute("customer.secret", new { encrypted = broken });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Invalid_encrypted_payload_is_never_forwarded()
    {
        var response = await Execute("customer.secret", new { encrypted = "not-valid-base64!!!" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Valid_encrypted_payload_is_forwarded()
    {
        var encrypted = AesTestHelper.Encrypt("""{"urlId":"123"}""");
        var response = await Execute("customer.secret", new { encrypted });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(_factory.Destination.Requests);
        Assert.Contains("/customers/123", _factory.Destination.Requests[0].Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upstream_timeout_returns_504()
    {
        _factory.Destination.Delay = TimeSpan.FromSeconds(5);

        var response = await Execute("customer.slow", new { urlId = "123" });

        Assert.Equal((HttpStatusCode)504, response.StatusCode);
        Assert.Single(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Upstream_http_error_is_returned()
    {
        _factory.Destination.StatusCode = HttpStatusCode.InternalServerError;
        _factory.Destination.ResponseBody = """{"error":"no"}""";

        var response = await Execute("customer.get", new { urlId = "123" });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Single(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Cancellation_is_propagated()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Execute("customer.get", new { urlId = "123" }, cancelled.Token));

        Assert.Empty(_factory.Destination.Requests);
    }

    [Fact]
    public async Task Configuration_concurrency_conflict_returns_409()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProxyDbContext>();
        var operation = await db.Operations.SingleAsync(item => item.Key == "customer.get");
        var oldVersion = operation.RowVersion.ToArray();

        var first = await _client.PutAsJsonAsync(
            $"/api/operations/{operation.Id}",
            new UpdateOperationRequest { IsEnabled = true, RowVersion = oldVersion });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await _client.PutAsJsonAsync(
            $"/api/operations/{operation.Id}",
            new UpdateOperationRequest { IsEnabled = false, RowVersion = oldVersion });
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Audit_log_is_written_for_success_and_rejection()
    {
        await Execute("customer.get", new { urlId = "123" });
        await Execute("does.not.exist", new { urlId = "123" });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProxyDbContext>();
        var logs = await db.RequestLogs.ToListAsync();

        Assert.Contains(logs, log => log.OperationKey == "customer.get" && log.Forwarded);
        Assert.Contains(logs, log => log.Outcome == "Rejected" && !log.Forwarded);
    }

    private async Task<HttpResponseMessage> Execute(string clientId, object json, CancellationToken cancellationToken = default)
    {
        return await _client.PostAsJsonAsync(
            "/api/proxy/execute",
            new { clientId, json },
            cancellationToken);
    }
}
